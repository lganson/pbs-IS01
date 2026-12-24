using System.Collections.Generic;
using System.Linq;
using Standard_Library;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace DefaultNamespace
{
    public class CameraViewConeTracker : Singleton<CameraViewConeTracker>
    {
        [SerializeField] private AnimationCurve scanningVelocityThreshold;
        [SerializeField, Tooltip("Multiplier for the curve in deg")] private float velocityThresholdMultiplier;
        [SerializeField, Range(0f,1f)] private float timeOnCurveToScanning;
        private static Camera _camera;
        private Quaternion _prevCameraRotation;
        private float _angularVelocity;
        private float _timeOnCurve;
        private readonly List<ViewTracker> _objectViewTrackers = new List<ViewTracker>();
        public void Start()
        {
            _camera = Camera.main;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        
        private void OnSceneLoaded(Scene arg0, LoadSceneMode arg1)
        {
            _camera = Camera.main;
            if(_camera) _prevCameraRotation = _camera.transform.rotation;
            else _prevCameraRotation = Quaternion.identity;
            _objectViewTrackers.Clear();
        }

        public void SetCamera(Camera cam)
        {
            _camera = cam;
        }
        public void Update()
        {
            foreach (var objectViewTracker in _objectViewTrackers.ToList())
            {
                if (objectViewTracker.ConstraintsPass())
                {
                    objectViewTracker.UEvent?.Invoke();
                    if (objectViewTracker.RemoveOnComplete)
                    {
                        _objectViewTrackers.Remove(objectViewTracker);
                    }
                }
            }

            if (Time.deltaTime <= 0f) return;
            Quaternion rotationDelta = _camera.transform.rotation * Quaternion.Inverse(_prevCameraRotation);
            
            rotationDelta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
            {
                angle -= 360f;
            }
            _angularVelocity = angle/Time.deltaTime;
            _prevCameraRotation =  _camera.transform.rotation;
            EvaluateCameraMovementState();
        }
        public UnityEvent CreateObjectViewTracker(Collider target, List<IViewTrackerConstraint> constraints, bool removeOnComplete)
        {
            UnityEvent callback = new UnityEvent();
            ViewTracker vt = new ViewTracker(target, callback, constraints, removeOnComplete);
            _objectViewTrackers.Add(vt);
            return callback;
        }
        

        public float AngleToCamera(Transform target)
        {
            Vector3 directionToCamera = target.position-_camera.transform.position;
            float angle = Vector3.Angle(directionToCamera, _camera.transform.forward);
            return angle;
        }

        private class ViewTracker
        {
            private readonly Collider _target;
            public readonly UnityEvent UEvent;
            private readonly List<IViewTrackerConstraint> _constraints;
            public readonly bool RemoveOnComplete = false;
            public ViewTracker(Collider target, UnityEvent uEvent,  List<IViewTrackerConstraint> constraints)
            {
                _target = target;
                UEvent = uEvent;
                _constraints = constraints;
            }
            public ViewTracker(Collider target, UnityEvent uEvent,  List<IViewTrackerConstraint> constraints, bool removeOnComplete)
            {
                _target = target;
                UEvent = uEvent;
                _constraints = constraints;
                RemoveOnComplete = removeOnComplete;
            }
            public bool ConstraintsPass()
            {
                foreach (var constraint in _constraints)
                {
                    if (!constraint.ConstraintMet(_target, _camera))
                    {
                        Debug.LogWarning(constraint);
                        return false;
                    }
                }
                return true;
            } 
        }


        public void ClearTrackers()
        {
            _objectViewTrackers.Clear();
        }
        private void EvaluateCameraMovementState()
        {
            if (_angularVelocity >= scanningVelocityThreshold.Evaluate(_timeOnCurve) * velocityThresholdMultiplier)
            {
                _timeOnCurve += Time.deltaTime;
            }
            else
            {
                _timeOnCurve -= Time.deltaTime;
            }

            _timeOnCurve = Mathf.Clamp(_timeOnCurve, 0f, 1f);
            //Debug.Log(_angularVelocity + " " + GetHeadMovementState());
        }

        public HeadMovementState GetHeadMovementState()
        {
            if (_timeOnCurve >= timeOnCurveToScanning)
            {
                return HeadMovementState.Scanning;
            }
            else return HeadMovementState.Static;
        }

        public float GetHeadVelocity()
        {
            return _angularVelocity;
        }
    }
    public interface IViewTrackerConstraint
    {
        public  bool ConstraintMet(Collider target, Camera cam);
    }

    public class HeadAngleConstraint : IViewTrackerConstraint
    {
        private readonly float _angleDeltaConstraint;
        private readonly bool _lessThan;
        public HeadAngleConstraint(float angleDelta)
        {
            _angleDeltaConstraint = angleDelta;
            _lessThan = true;
        }
        public HeadAngleConstraint(float angleDelta, bool lessThan)
        {
            _angleDeltaConstraint = angleDelta;
            _lessThan = lessThan;
        }
        public bool ConstraintMet(Collider target, Camera cam)
        {
            if (!cam)
            {
                Debug.LogWarning("No camera found");
                return false;
            }
            Vector3 forward = cam.transform.forward;
            //Debug.Log(Vector3.Angle(target.transform.position - cam.transform.position, forward) < _angleDeltaConstraint);
            return (Vector3.Angle(target.transform.position-cam.transform.position, forward) < _angleDeltaConstraint) && _lessThan;
        }
    }
    public class GazeConstraint : IViewTrackerConstraint
    {
        private readonly float _angleDeltaConstraint;
        private readonly bool _lessThan;
        public GazeConstraint(float angleDelta)
        {
            _angleDeltaConstraint = angleDelta;
            _lessThan = true;
        }
        public GazeConstraint(float angleDelta, bool lessThan)
        {
            _angleDeltaConstraint = angleDelta;
            _lessThan = lessThan;
        }
        public bool ConstraintMet(Collider target, Camera cam)
        {
            var eyeTracking = EyeTrackingManager.GetInstance();
            if (!cam)
            {
                Debug.LogWarning("No camera found");
                return false;
            }
            //Debug.Log(Vector3.Angle(target.transform.position-cam.transform.position, eyeTracking.GetCenterTargetPosition()));
            return (Vector3.Angle(target.transform.position-cam.transform.position, eyeTracking.GetCenterTargetPosition()) < _angleDeltaConstraint) && _lessThan;
        }
    }

    public class InViewConstraint : IViewTrackerConstraint
    {
        private bool _inverted;

        public InViewConstraint(bool inverted)
        {
            _inverted = inverted;
        }
        public bool ConstraintMet(Collider target, Camera cam)
        {
            return ObjectInView(target, cam);
        }

        private bool ObjectInView(Collider target, Camera cam)
        {
            if (!cam)
            {
                Debug.LogWarning("No camera found");
                return false;
            }
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            if(_inverted) return !GeometryUtility.TestPlanesAABB(planes,target.bounds);
            return GeometryUtility.TestPlanesAABB(planes, target.bounds) ;
        }
    }
    
    public enum HeadMovementState {
        Static,
        Scanning,
    }
}