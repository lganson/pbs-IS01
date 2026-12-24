

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DefaultNamespace;
using Standard_Library;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;
using Task = System.Threading.Tasks.Task;
using UnityEngine.InputSystem;

[Serializable]
public class LiminalSpacesVisualSearchRunner : BlockRunner
{
    
    /**
     * Update generate spawns to be able to spawn targets out of the camera's current view cone
     * Implement the new input system using the primary and secondary buttons
     * Test if the sequential background loading is working correctly
     */
    [Header("Spawn Manager Config")]
        [SerializeField] private bool forceUnseeded = true;
        private const bool IgnoreAutoProgressTimer = false;
        [SerializeField] private VisualSearchSpawnManager spawnManagerPrefab;
        [SerializeField] private BackgroundConfig[] availableBackgrounds;
        [SerializeField] private int numScenes;
        [SerializeField] private int numTrialsPerBackground;
        [SerializeField] private bool blockedScenes;
        
        [Header("Visual Search Config")] 
        [SerializeField] private bool occlusionEnabled;
        [SerializeField] private Texture2D activeScotoma;
        [SerializeField] private bool movementEnabled;
        [SerializeField] private int searchTimeoutMs = 60000;
        [SerializeField] private bool automaticallyProgressBetweenTrials = true;
        [SerializeField, Tooltip("Only matters if automatically progress is on")] private int timeBetweenTrialsMs = 750;
        [SerializeField] private int timeBetweenTrialsMaxMs = 1500;
        [SerializeField] private string leftControllerName = "LeftHand Controller";
        [SerializeField] private string rightControllerName = "RightHand Controller";
        
        private VisualSearchSpawnManager _spawnManagerInstance;
        //private List<SpawnManagerConfig> _spawnManagers = new List<SpawnManagerConfig>();
        private Collider _target;
        private XRRayInteractor _leftRayInteractor;
        private XRRayInteractor _rightRayInteractor;
        private bool _searchComplete;
        private BackgroundConfig _activeBackground;

        public override void InitBlock()
        {
            try
            {
                //_spawnManagers.Clear();
                int offset = DataTracker.GetInstance().GetParticipantNumber();
                var objPool = PersistentObjectPoolManager.GetPool<SpawnManagerConfig>();
                var shuffledBackgrounds = availableBackgrounds.ToList();
                shuffledBackgrounds.Shuffle();

                //Check persistent pool to make sure that there are objects to pull from
                //If not use the available backgrounds defined in this task object to add more
                if (!objPool.HasNext()) //objPool empty or not initialized
                {
                    List<SpawnManagerConfig> spawnManagers = new List<SpawnManagerConfig>();
                    if (blockedScenes)
                    {

                        foreach (BackgroundConfig mat in shuffledBackgrounds)
                        {
                            for (int i = 0; i < numTrialsPerBackground; i++)
                            {
                                spawnManagers.Add(new SpawnManagerConfig(spawnManagerPrefab, offset, mat));
                                offset++;
                            }
                        }
                    }
                    else
                    {
                        for (int i = 0; i < numTrialsPerBackground; i++)
                        {
                            foreach (BackgroundConfig mat in shuffledBackgrounds)
                            {
                                spawnManagers.Add(new SpawnManagerConfig(spawnManagerPrefab, offset, mat));
                                offset++;
                            }
                        }
                    }

                    objPool.InitPool(spawnManagers);
                }


                //Init spawn managers
                // int offset = 0;
                //
                // if (blockedScenes)
                // {
                //     foreach (BackgroundConfig mat in availableBackgrounds)
                //     {
                //         for (int i = 0; i < numTrialsPerBackground; i++)
                //         {
                //             _spawnManagers.Add(new SpawnManagerConfig(spawnManagerPrefab, offset, mat));
                //             offset++;
                //         }
                //     }
                // }
                // else
                // {
                //     for (int i = 0; i < numTrialsPerBackground; i++)
                //     {
                //         foreach (BackgroundConfig mat in availableBackgrounds)
                //         {
                //             _spawnManagers.Add(new SpawnManagerConfig(spawnManagerPrefab, offset, mat));
                //             offset++;
                //         }
                //     }
                // }

                _leftRayInteractor = GameObject.Find(leftControllerName).GetComponent<XRRayInteractor>();
                _rightRayInteractor = GameObject.Find(rightControllerName).GetComponent<XRRayInteractor>();
                EnableRays(false);
                EyeTrackingOcclusion.GetInstance().occlusionEnabled = occlusionEnabled;
                if (occlusionEnabled)
                {
                    EyeTrackingOcclusion.GetInstance().SetActiveOcclusion(activeScotoma);
                }
            }
            catch (Exception e)
            {
                Debug.LogError(e.Message);
            }
        }

        private async Task GenerateSpawns()
        {
            try
            {
                var manager = GetNextManager();
                if (_spawnManagerInstance != null)
                {
                    if (_activeBackground != manager.background)
                    {
                        _spawnManagerInstance.ClearSpawnedObjects(true);
                        _activeBackground = manager.background;
                        Object.Destroy(_spawnManagerInstance.gameObject);
                        _spawnManagerInstance = Object.Instantiate(manager.spawnManager);
                    }
                    else
                    {
                        _spawnManagerInstance.ClearSpawnedObjects(false);
                    }
                }
                else
                {
                    _spawnManagerInstance = Object.Instantiate(manager.spawnManager);
                    _activeBackground = manager.background;
                }


                _spawnManagerInstance.SetSpawnObjectOffset(manager.objOffset);
                _spawnManagerInstance.SetBackgroundMaterial(manager.background.background);
                if (counterbalanceByParticipantNumber)
                {
                    _spawnManagerInstance.SetSpawnObjectOffset(DataTracker.GetInstance().GetParticipantNumber() +
                                                               manager.objOffset);
                }
                
                if (forceUnseeded) _spawnManagerInstance.SetSeeded(false);
                await _spawnManagerInstance.GenerateSpawns(movementEnabled, true); //need to find a way to force objects to spawn outside of view. This should probably be done via the camera view cone thing but tbd
                _target = _spawnManagerInstance.GetTarget().GetComponent<Collider>();
                _spawnManagerInstance.EnableSpawnsVisible(false);
                _spawnManagerInstance.SetBackgroundShellRotation(manager.background.rotationDeg);
            }
            catch (Exception e)
            {
                Debug.LogError("Failed to generate spawns, " + e.Message);
            }
            Debug.Log(_target);
            if (_target == null)
            {
                Debug.LogError("Failed to generate correctly");
            }
        }
        public override void RunBlock(bool logData)
        {
            _ = Run(logData);
        }

        private async Task Run(bool logData)
        {
            Debug.Log("Enter run");
            InputAction leftPrimaryButton = InputManager.GetInstance().GetAction("XRI Left Interaction/Primary Button");
            InputAction rightPrimaryButton = InputManager.GetInstance().GetAction("XRI Right Interaction/Primary Button");
            UnityEvent<bool> eitherButtonPressed = new UnityEvent<bool>();
            InputManager.OnEitherTriggerPressed.AddListener((val) => eitherButtonPressed?.Invoke(val));

            Action<InputAction.CallbackContext> leftButton = (_) =>
            {
                Debug.Log("Left Button Pressed");
                eitherButtonPressed.Invoke(true);
            };
            Action<InputAction.CallbackContext> rightButton = (_) =>
            {
                Debug.Log("Right Button Pressed");
                eitherButtonPressed.Invoke(false);
            };
            leftPrimaryButton.performed += leftButton;
            rightPrimaryButton.performed += rightButton;
            
            VisualSearchBlockData vsb = new VisualSearchBlockData()
            {
                blockName = blockName,
                timeStart = Time.time,
                scotomaActive = occlusionEnabled,
            };
            Debug.Log("Starting trials");

            for (int i = 0; i < numTrialsPerBackground*numScenes; i++)
            {
                Debug.Log("Starting trial");
                await GenerateSpawns(); 
                Debug.Log(_spawnManagerInstance);
                _spawnManagerInstance.EnableSpawnsVisible(true);
                Task timeout = null;

                if (!Application.isPlaying)
                {
                    if(_spawnManagerInstance) Object.Destroy(_spawnManagerInstance);
                    _spawnManagerInstance = null;
                    onBlockComplete?.Invoke();
                    return;
                }
                _searchComplete = false;
                ConditionData data = new ConditionData
                {
                    trialTimeStart = Time.time,
                    shape = _spawnManagerInstance.GetShape().ToString(),
                    inView = !_spawnManagerInstance.name.ToLower().Contains("out"),
                    shapeRadius = _spawnManagerInstance.GetRadius(),
                    targetName = _spawnManagerInstance.GetTarget().name.Replace("(Clone)", "").Trim(),
                    density = _spawnManagerInstance.GetDensity().ToString()
                };

                UnityEvent enterViewTrackerCallback = CameraViewConeTracker.GetInstance().CreateObjectViewTracker(_target, 
                    new List<IViewTrackerConstraint>() {new InViewConstraint(false)}, false);
                UnityEvent exitViewTrackerCallback = CameraViewConeTracker.GetInstance().CreateObjectViewTracker(_target, 
                    new List<IViewTrackerConstraint>() {new InViewConstraint(true)}, false);
                
                data.seed = _spawnManagerInstance.GetSeed();
                data.initialTargetPosition = _target.transform.position;
                data.initialTargetRotation = _target.transform.rotation.eulerAngles;
                data.startPosition = new  InputDevicePositionData(InputManager.GetInstance().GetDeviceCollection());
                data.generatorPrefabName = _activeBackground.background.name;
                bool targetInView = false;
                
                float lastTimeSeen= Time.time;
                
                enterViewTrackerCallback.AddOnce(() =>
                {
                    data.objectEnterViewTime = Time.time;
                    timeout = SearchTimeout(Application.exitCancellationToken);
                });
                
                enterViewTrackerCallback.AddListener(() =>
                {
                    if (targetInView) return;
                    lastTimeSeen = Time.time;
                    targetInView = true;
                    data.numTimesObjEnterView++;
                });
                
                exitViewTrackerCallback.AddListener(() =>
                {
                    if (!targetInView) return;
                    targetInView = false;
                    data.missEvents.Add(new MissEvent(Time.time, Time.time-lastTimeSeen));
                });
                await Task.Yield();


                void EitherTriggerPressedAction(bool left)
                {
                    Debug.Log(left ? "Left" : "Right" + " Pressed");
                    EnableRays(false);
                    data.finalTargetPosition = _target.transform.position;
                    data.finalTargetRotation = _target.transform.rotation.eulerAngles;
                    data.triggerPressedTime1 = Time.time;
                    data.triggerPressedTime2 = -1;
                    data.trigger1Position = new InputDevicePositionData(InputManager.GetInstance().GetDeviceCollection());
                    data.trigger1HeadMovementState = CameraViewConeTracker.GetInstance().GetHeadMovementState().ToString();
                    _searchComplete = true;
                    data.handUsed = left ? "Left" : "Right";
                    data.sinceLastViewReactionTime = data.triggerPressedTime1 - lastTimeSeen;
                    data.sinceFirstViewReactionTime = data.triggerPressedTime1 - data.objectEnterViewTime;
                    data.overallReactionTime = data.triggerPressedTime1 - data.trialTimeStart;
                    data.indicatorTime = -1;
                }

                eitherButtonPressed.AddOnce(EitherTriggerPressedAction);
                
                var tracker = CameraViewConeTracker.GetInstance();
                var cam = Camera.main.transform;
                while (!_searchComplete && (timeout == null || (!timeout.IsCompleted && !timeout.IsCanceled)))
                {
                    var state = tracker.GetHeadMovementState();
                    if(state == HeadMovementState.Scanning) data.timeHeadScanning += Time.deltaTime;
                    else data.timeHeadStatic += Time.deltaTime;
                    data.headMovementSeries.Add(Time.time, new HeadMovementData(state, tracker.GetHeadVelocity(), cam.rotation, cam.position));
                    await Task.Yield();
                }
                enterViewTrackerCallback.RemoveAllListeners();
                CameraViewConeTracker.GetInstance().ClearTrackers();
                if (timeout == null || (timeout.IsCompleted && !timeout.IsCanceled)) data.timedOut = true;
                vsb.conditions.Add(data);
                _target.gameObject.SetActive(false); //hide object, it will be destroyed later
                if (automaticallyProgressBetweenTrials)
                {
                    if (!IgnoreAutoProgressTimer) await Task.Delay(UnityEngine.Random.Range(timeBetweenTrialsMs, timeBetweenTrialsMaxMs));
                }
                else
                {
                     bool waitForTrigger = false;
                     InputManager.OnBothTriggersPressed.AddOnce(() => waitForTrigger = true);
                     while (!waitForTrigger) await Task.Yield();
                }
            }
            vsb.timeEnd = Time.time;
            if (logData) DataTracker.GetInstance().AppendData(vsb);
            InputManager.OnBothTriggersPressed?.RemoveAllListeners();
            InputManager.OnEitherTriggerPressed?.RemoveAllListeners();
            _spawnManagerInstance.ClearSpawnedObjects();
            Object.Destroy(_spawnManagerInstance);
            leftPrimaryButton.performed -= leftButton;
            rightPrimaryButton.performed -= rightButton;
            onBlockComplete?.Invoke();
        }


        public void EnableRays(bool enabled)
        {
            _leftRayInteractor.enabled = enabled;
            _rightRayInteractor.enabled = enabled;
        }
        public async Task SearchTimeout(CancellationToken ct)
        {
            try
            {
                await Task.Delay(searchTimeoutMs, ct);
                if (!_searchComplete)
                {
                    //Debug.Log("Search timed out");
                }
            }
            catch (OperationCanceledException oce)
            {
                Debug.Log(oce.Message);
            }
        }

        private SpawnManagerConfig GetNextManager()
        {
            var objPool = PersistentObjectPoolManager.GetPool<SpawnManagerConfig>();
            Debug.Log(objPool);
            return objPool.GetNext();
        }
        [Serializable]
        public class SpawnManagerConfig
        {
            public SpawnManagerConfig(VisualSearchSpawnManager spawnManager, int objOffset, BackgroundConfig background)
            {
                this.spawnManager = spawnManager;
                this.objOffset = objOffset;
                this.background = background;
            }
            public VisualSearchSpawnManager spawnManager;
            public int objOffset;
            public BackgroundConfig background;
        }

        [Serializable]
        public class BackgroundConfig
        {
            public Material background;
            public Vector3 rotationDeg;
        }
    }
