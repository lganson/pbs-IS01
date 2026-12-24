using System;
using System.Collections.Generic;
using System.Threading;
using Standard_Library;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;
using Task = System.Threading.Tasks.Task;
namespace DefaultNamespace
{
    [Serializable]
    public class VisualSearchRunner : BlockRunner
    {
        [Header("Spawn Manager Config")]
        [SerializeField] private bool forceUnseeded = true;
        private const bool IgnoreAutoProgressTimer = false;
        [SerializeField] private SpawnManagerConfig[] spawnManagerPrefabs;
        [Header("Visual Search Config")] 
        [SerializeField] private bool occlusionEnabled;
        [SerializeField] private Texture2D activeScotoma;
        [SerializeField] private bool movementEnabled;
        [FormerlySerializedAs("rounds")] [SerializeField, Range(1,100)] private int trials;
        [SerializeField] private int searchTimeoutMs = 10000;
        [SerializeField] private bool automaticallyProgressBetweenTrials = true;
        [SerializeField, Tooltip("Only matters if automatically progress is on")] private int timeBetweenTrialsMs = 750;
        [SerializeField] private string leftControllerName = "LeftHand Controller";
        [SerializeField] private string rightControllerName = "RightHand Controller";

        [Header("Fixation Config")] 
        [SerializeField] private GameObject fixationPrefab;
        [SerializeField] private int fixationDurationMs = 750; 
        [SerializeField] private int fixationToDisplayMs = 750;
        
        private VisualSearchSpawnManager _spawnManagerInstance;
        private List<SpawnManagerConfig> _spawnManagers = new List<SpawnManagerConfig>();
        private Collider _target;
        private XRRayInteractor _leftRayInteractor;
        private XRRayInteractor _rightRayInteractor;
        private bool _searchComplete;

        
        public override void InitBlock()
        {
            _spawnManagers.Clear();
            for (int i = 0; i < trials / spawnManagerPrefabs.Length; i++)
            {
                foreach (SpawnManagerConfig spawnManager in spawnManagerPrefabs)
                {
                    _spawnManagers.Add(spawnManager);
                }
            }
            _leftRayInteractor = GameObject.Find(leftControllerName).GetComponent<XRRayInteractor>();
            _rightRayInteractor = GameObject.Find(rightControllerName).GetComponent<XRRayInteractor>();
            EnableRays(false);
            EyeTrackingOcclusion.GetInstance().occlusionEnabled = occlusionEnabled;
            if (occlusionEnabled)
            {
                EyeTrackingOcclusion.GetInstance().SetActiveOcclusion(activeScotoma);
            }
        }

        private async Task GenerateSpawns()
        {
            try
            {
                if (_spawnManagerInstance != null)
                {
                    _spawnManagerInstance.ClearSpawnedObjects();
                    Object.Destroy(_spawnManagerInstance);
                }

                var manager = GetNextManager();
                _spawnManagerInstance = Object.Instantiate(manager.spawnManager);
                float rad = _spawnManagerInstance.GetRadius();
                _leftRayInteractor.maxRaycastDistance = rad;
                _rightRayInteractor.maxRaycastDistance = rad;
                _spawnManagerInstance.SetSpawnObjectOffset(manager.objOffset);
                if (counterbalanceByParticipantNumber)
                {
                    _spawnManagerInstance.SetSpawnObjectOffset(DataTracker.GetInstance().GetParticipantNumber() +
                                                               manager.objOffset);
                }

                if (forceUnseeded) _spawnManagerInstance.SetSeeded(false);
                await _spawnManagerInstance.GenerateSpawns(movementEnabled);
                _target = _spawnManagerInstance.GetTarget().GetComponent<Collider>();
                _spawnManagerInstance.EnableSpawnsVisible(false);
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
            async void AddDelayed(UnityEvent<bool> uEvent, UnityAction<bool> action)
            {
                await Task.Delay(10);
                uEvent.AddOnce(action);
            }
            VisualSearchBlockData vsb = new VisualSearchBlockData()
            {
                blockName = blockName,
                timeStart = Time.time,
                scotomaActive = occlusionEnabled,
            };
            for (int i = 0; i < trials; i++)
            {
                Debug.Log("Starting trial");
                await GenerateSpawns(); //add something to hide spawns here
                
                //spawn fixation
                var fixation = Object.Instantiate(fixationPrefab, new Vector3(0,0,_spawnManagerInstance.GetRadius()),  Quaternion.identity);
                Debug.Log("Spawned fixation: " + fixation);
                UnityEvent fixationCallback = CameraViewConeTracker.GetInstance().CreateObjectViewTracker(fixation.GetComponent<Collider>(), 
                    new List<IViewTrackerConstraint>() {new GazeConstraint(25), new HeadAngleConstraint(15)}, true);
                bool fixationFound = false;
                fixationCallback.AddOnce(()=> fixationFound = true);
                //wait 
                float fixationStart = Time.time;
                while (!fixationFound || Time.time-fixationDurationMs/1000f < fixationStart)
                {
                    if (!_target)
                    {
                        break;
                    }
                    await Task.Yield();
                }

                if (!_target || !fixation)
                {
                    Debug.LogError("Target does not exist. Skipping");
                    continue;
                }
                //await Task.Delay(fixationDurationMs);
                //clear fix 
                Object.Destroy(fixation);
                //wait 
                await Task.Delay(fixationToDisplayMs);
                //spawn
                _spawnManagerInstance.EnableSpawnsVisible(true);
                Task timeout = SearchTimeout(Application.exitCancellationToken);
                InputManager.OnBothTriggersPressed?.RemoveAllListeners();
                InputManager.OnEitherTriggerPressed?.RemoveAllListeners();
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
                data.generatorPrefabName = _spawnManagerInstance.name.Replace("(Clone)", "");
                bool targetInView = false;
                
                float lastTimeSeen= Time.time;
                
                enterViewTrackerCallback.AddOnce(() =>
                {
                    data.objectEnterViewTime = Time.time;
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
                 UnityAction<bool> eitherTriggerPressedAction = (left) =>
                {
                    EnableRays(false);
                    data.finalTargetPosition =  _target.transform.position;
                    data.finalTargetRotation = _target.transform.rotation.eulerAngles;
                    Vector3 pointerLoc = CapturePointerLocation(_target.transform.position, ref data);
                    data.pointerGuessLocation = pointerLoc;
                    data.pointerDistanceToTarget = Vector3.Distance(pointerLoc, _target.transform.position);
                    data.triggerPressedTime2 = Time.time;
                    data.trigger2Position =
                        new InputDevicePositionData(InputManager.GetInstance().GetDeviceCollection());
                    _searchComplete = true;
                    data.handUsed = left ? "Left" : "Right";
                    data.sinceLastViewReactionTime = data.triggerPressedTime1 - lastTimeSeen;
                    data.sinceFirstViewReactionTime = data.triggerPressedTime1 - data.objectEnterViewTime;
                    data.overallReactionTime = data.triggerPressedTime2 - data.trialTimeStart;
                    data.indicatorTime = data.triggerPressedTime2 - data.triggerPressedTime1;
                };
                // UnityAction<bool> eitherTriggerAction1 = (left) =>
                // {
                //     
                // };
                InputManager.OnEitherTriggerPressed.AddOnce((left) =>
                {
                    data.triggerPressedTime1 = Time.time;
                    data.trigger1Position = new InputDevicePositionData(InputManager.GetInstance().GetDeviceCollection());
                    data.trigger1HeadMovementState = CameraViewConeTracker.GetInstance().GetHeadMovementState().ToString();
                    AddDelayed(InputManager.OnEitherTriggerPressed, eitherTriggerPressedAction);
                    EnableRay(left, true);
                });
                var tracker = CameraViewConeTracker.GetInstance();
                var cam = Camera.main.transform;
                while (!_searchComplete && !timeout.IsCompleted && !timeout.IsCanceled)
                {
                    var state = tracker.GetHeadMovementState();
                    if(state == HeadMovementState.Scanning) data.timeHeadScanning += Time.deltaTime;
                    else data.timeHeadStatic += Time.deltaTime;
                    data.headMovementSeries.Add(Time.time, new HeadMovementData(state, tracker.GetHeadVelocity(), cam.rotation, cam.position));
                    await Task.Yield();
                }
                enterViewTrackerCallback.RemoveAllListeners();
                CameraViewConeTracker.GetInstance().ClearTrackers();
                if (timeout.IsCompleted && !timeout.IsCanceled) data.timedOut = true;
                vsb.conditions.Add(data);
                _spawnManagerInstance.ClearSpawnedObjects();
                if (automaticallyProgressBetweenTrials)
                {
                    if (!IgnoreAutoProgressTimer) await Task.Delay(timeBetweenTrialsMs);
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
            onBlockComplete?.Invoke();
        }
        private Vector3 CapturePointerLocation(Vector3 targetPosition, ref ConditionData data)
        {
            Vector3 closestPoint = Vector3.zero;
            float closestDist = float.MaxValue;
            Vector3 leftRayEndPoint = _leftRayInteractor.rayEndPoint;
            //Debug.Log("Left pointer location" + leftRayEndPoint);
            if (closestDist > Vector3.Distance(leftRayEndPoint, targetPosition))
            {
                closestPoint = leftRayEndPoint;
                closestDist = Vector3.Distance(leftRayEndPoint, targetPosition);
            }
            Vector3 rightRayEndPoint = _rightRayInteractor.rayEndPoint;
            //Debug.Log("Right pointer location" + rightRayEndPoint);
            if (closestDist > Vector3.Distance(rightRayEndPoint, targetPosition))
            {
                closestPoint = rightRayEndPoint;
                Vector3.Distance(rightRayEndPoint, targetPosition);
            }
            return closestPoint;
        }
        public void EnableRay(bool  left, bool enabled)
        {
            if(left) _leftRayInteractor.enabled = enabled;
            else _rightRayInteractor.enabled = enabled;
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
            var manager = _spawnManagers[UnityEngine.Random.Range(0,_spawnManagers.Count)];
            _spawnManagers.Remove(manager);
            return manager;
        }
        [Serializable]
        private class SpawnManagerConfig
        {
            public VisualSearchSpawnManager spawnManager;
            public int objOffset;
        }
    }
}