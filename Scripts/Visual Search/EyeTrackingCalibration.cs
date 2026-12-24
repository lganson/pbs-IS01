using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using VIVE.OpenXR;

namespace DefaultNamespace
{
    public class EyeTrackingCalibration : MonoBehaviour
    {
        [Header("Calibration Process")]
        [SerializeField] private GameObject calibrationTargetPrefab;
        [SerializeField] private float calibrationReactionTime = 0.5f;
        [SerializeField] private float calibrationLingerTime = 2f;
        [SerializeField] private Vector3 gridWorldOffset = new Vector3(0, 0, 6);
        [SerializeField] private Vector2 gridWorldBounds = new Vector2(5, 3);
        [SerializeField, Range(0, 1)] private float minimumValidEyeDataPercent = 0.5f;
        [SerializeField] private float maxAngleDeltaForValidData = 5f;

        [Header("Validation Settings")]
        [SerializeField] private float validationTimeLimit = 5f;
        [SerializeField] private float maxValidationAngleError = 3f;
        [SerializeField] private bool autoRestartOnValidationFailure = true;

        [Header("Calibration Properties")]
        [SerializeField] private float calibrationRadius = 0.25f;
        [SerializeField] private Vector2Int offsetGridSize = new Vector2Int(5, 5);
        [SerializeField] private AnimationCurve dropOffCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        private CalibrationData[,] _offsetGrid;
        private readonly List<CalibrationTarget> _calibrationTargets = new List<CalibrationTarget>();
        private Coroutine _calibrationRoutine;

        public UnityEvent onValidationSucceeded;
        public UnityEvent onValidationFailed;

        [ContextMenu("Start Calibration Sequence")]
        public void StartCalibration()
        {
            if (_calibrationRoutine != null)
            {
                StopCoroutine(_calibrationRoutine);
            }

            CleanupTargets();
            SpawnGridTargets();

            _offsetGrid = new CalibrationData[offsetGridSize.x, offsetGridSize.y];
            _calibrationRoutine = StartCoroutine(RunCalibration());
        }

        [ContextMenu("Start Validation Sequence")]
        public void StartValidation()
        {
            CleanupTargets();
            SpawnGridTargets();
            StartCoroutine(ValidateCalibration());
        }
        private IEnumerator ValidateCalibration()
        {
            bool valid = false;
            while (!valid)
            {
                yield return RunValidation((res) => valid = res);
                if(!valid)
                {
                    Debug.LogWarning("Calibration validation failed.");
                    onValidationFailed?.Invoke();
                }
            }
            Debug.Log("Calibration valid.");
            onValidationSucceeded?.Invoke();
        }
        public void OnDestroy()
        {
            EyeTrackingManager.OnEyesUpdated.RemoveListener(TestEyeTrackingCalibration);
        }

        private void CleanupTargets()
        {
            foreach (CalibrationTarget calibrationTarget in _calibrationTargets)
            {
                calibrationTarget.Destroy();
            }
            _calibrationTargets.Clear();
        }

        private void SpawnGridTargets()
        {
            float xIncrement = gridWorldBounds.x / (offsetGridSize.x - 1) * 2;
            float yIncrement = gridWorldBounds.y / (offsetGridSize.y - 1);
            Transform cameraTransform = Camera.main.transform;

            for (int x = 0; x < offsetGridSize.x; x++)
            {
                for (int y = 0; y < offsetGridSize.y; y++)
                {
                    GameObject targetObj = Instantiate(calibrationTargetPrefab, cameraTransform);
                    Vector3 gridPosition = new Vector3(-gridWorldBounds.x + x * xIncrement, y * yIncrement, 0);
                    targetObj.transform.localPosition = gridWorldOffset + gridPosition;

                    _calibrationTargets.Add(new CalibrationTarget
                    {
                        GameObject = targetObj,
                        GridLoc = new Vector2Int(x, y)
                    });

                    targetObj.SetActive(false);
                }
            }
        }

        private IEnumerator RunCalibration()
        {
            EyeTrackingManager.OnEyesUpdated.RemoveListener(TestEyeTrackingCalibration);
            EyeTrackingManager.OnEyesUpdated.AddListener(TestEyeTrackingCalibration);
            EyeTrackingManager.GetInstance().UpdateEyeOffsets(Quaternion.identity, Quaternion.identity);

            yield return null;

            foreach (CalibrationTarget target in _calibrationTargets)
            {
                yield return new WaitForSeconds(calibrationReactionTime);
                target.GameObject.SetActive(true);

                bool gridLocValidationComplete = false;
                while (!gridLocValidationComplete)
                {
                    List<EyeTrackingManager.EyeData> eyeData = new List<EyeTrackingManager.EyeData>();
                    UnityAction<EyeTrackingManager.EyeData> addEyeData = eyeData.Add;

                    EyeTrackingManager.OnEyesUpdated.AddListener(addEyeData);
                    yield return new WaitForSeconds(calibrationLingerTime);
                    EyeTrackingManager.OnEyesUpdated.RemoveListener(addEyeData);

                    gridLocValidationComplete = ProcessEyeTrackingData(eyeData, target.GridLoc, target.GameObject.transform.position);
                    eyeData.Clear();
                }

                target.GameObject.SetActive(false);
            }

            bool validationPassed = false;
            yield return StartCoroutine(RunValidation(result => validationPassed = result));

            if (validationPassed)
            {
                Debug.Log("Eye tracking calibration and validation PASSED successfully.");
                onValidationSucceeded?.Invoke();
            }
            else
            {
                Debug.LogWarning("Eye tracking validation FAILED.");
                onValidationFailed?.Invoke();

                if (autoRestartOnValidationFailure)
                {
                    Debug.Log("Resetting and restarting calibration...");
                    StartCalibration();
                }
            }
        }

        private IEnumerator RunValidation(Action<bool> callback)
        {
            foreach (CalibrationTarget target in _calibrationTargets)
            {
                yield return new WaitForSeconds(calibrationReactionTime);
                target.GameObject.SetActive(true);

                float timer = 0f;
                bool targetValidated = false;

                while (timer < validationTimeLimit)
                {
                    List<EyeTrackingManager.EyeData> eyeDataBatch = new List<EyeTrackingManager.EyeData>();
                    UnityAction<EyeTrackingManager.EyeData> collector = eyeDataBatch.Add;

                    EyeTrackingManager.OnEyesUpdated.AddListener(collector);
                    yield return new WaitForSeconds(0.5f); // Sample short bursts during validation window
                    EyeTrackingManager.OnEyesUpdated.RemoveListener(collector);

                    if (ValidateSampleAccuracy(eyeDataBatch, target.GameObject.transform.position))
                    {
                        targetValidated = true;
                        break;
                    }

                    timer += 0.5f;
                }

                target.GameObject.SetActive(false);

                if (!targetValidated)
                {
                    // If any point times out or fails validation limits
                    callback?.Invoke(false);
                    yield break;
                }
            }
            callback?.Invoke(true);
        }
    
        private bool ValidateSampleAccuracy(List<EyeTrackingManager.EyeData> eyeTrackingData, Vector3 targetPosition)
        {
            int validSamples = 0;
            float totalErrorAngle = 0f;

            foreach (EyeTrackingManager.EyeData eyeData in eyeTrackingData)
            {
                if (!eyeData.leftEyeData.gazeData.isValid || !eyeData.rightEyeData.gazeData.isValid) 
                    continue;

                GetWorldSpaceGaze(eyeData.leftEyeData.gazeData.gazePose, out Vector3 leftOrigin, out _);
                GetWorldSpaceGaze(eyeData.rightEyeData.gazeData.gazePose, out Vector3 rightOrigin, out _);

                Vector3 idealLeft = (targetPosition - leftOrigin).normalized;
                Vector3 idealRight = (targetPosition - rightOrigin).normalized;

                float leftError = Vector3.Angle(idealLeft, eyeData.leftEyeData.targetWorldPosition-leftOrigin);
                float rightError = Vector3.Angle(idealRight, eyeData.rightEyeData.targetWorldPosition-leftOrigin);

                if (leftError <= maxValidationAngleError && rightError <= maxValidationAngleError)
                {
                    validSamples++;
                    totalErrorAngle += (leftError + rightError) * 0.5f;
                }
            }

            float requiredValidSamples = eyeTrackingData.Count * minimumValidEyeDataPercent;
            return validSamples >= requiredValidSamples && validSamples > 0;
        }

        private bool ProcessEyeTrackingData(List<EyeTrackingManager.EyeData> eyeTrackingData, Vector2Int gridLoc, Vector3 targetPosition)
        {
            List<Quaternion> rightQuaternions = new List<Quaternion>();
            List<Quaternion> leftQuaternions = new List<Quaternion>();
            int validRight = 0;
            int validLeft = 0;

            foreach (EyeTrackingManager.EyeData eyeData in eyeTrackingData)
            {
                if (eyeData.rightEyeData.gazeData.isValid)
                {
                    Vector3 localOrigin = eyeData.rightEyeData.gazeData.gazePose.position.ToUnityVector();
                    Vector3 localDirection = (eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion() * Vector3.forward).normalized;
                    Vector3 idealRightDirection = targetPosition - localOrigin;

                    if (Vector3.Angle(idealRightDirection, localDirection) <= maxAngleDeltaForValidData)
                    {
                        rightQuaternions.Add(Quaternion.FromToRotation(localDirection, idealRightDirection));
                        validRight++;
                    }
                }

                if (eyeData.leftEyeData.gazeData.isValid)
                {
                    Vector3 localOrigin = eyeData.leftEyeData.gazeData.gazePose.position.ToUnityVector();
                    Vector3 localDirection = (eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion() * Vector3.forward).normalized;
                    Vector3 idealLeftDirection = targetPosition - localOrigin;

                    if (Vector3.Angle(idealLeftDirection, localDirection) <= maxAngleDeltaForValidData)
                    {
                        leftQuaternions.Add(Quaternion.FromToRotation(localDirection, idealLeftDirection));
                        validLeft++;
                    }
                }
            }

            if (validLeft < minimumValidEyeDataPercent * eyeTrackingData.Count || validRight < minimumValidEyeDataPercent * eyeTrackingData.Count)
            {
                return false;
            }

            Quaternion leftAvg = AverageQuaternions(leftQuaternions);
            Quaternion rightAvg = AverageQuaternions(rightQuaternions);
            _offsetGrid[gridLoc.x, gridLoc.y] = new CalibrationData(leftAvg, rightAvg);
            return true;
        }

        private void TestEyeTrackingCalibration(EyeTrackingManager.EyeData data)
        {
            GetWorldSpaceGaze(data.leftEyeData.gazeData.gazePose, out _, out Vector3 leftWorldDir);
            GetWorldSpaceGaze(data.rightEyeData.gazeData.gazePose, out _, out Vector3 rightWorldDir);

            var instance = EyeTrackingManager.GetInstance();
            instance.UpdateEyeOffsets(CalculateWeightedOffset(leftWorldDir, true), CalculateWeightedOffset(rightWorldDir, false));
        }

        private void GetWorldSpaceGaze(XrPosef pose, out Vector3 worldOrigin, out Vector3 worldDirection)
        {
            Vector3 localOrigin = pose.position.ToUnityVector();
            Vector3 localDirection = (pose.orientation.ToUnityQuaternion() * Vector3.forward).normalized;

            worldOrigin = EyeTrackingManager.GetInstance().GetXrOrigin().transform.TransformPoint(localOrigin);
            worldDirection = EyeTrackingManager.GetInstance().GetXrOrigin().transform.TransformDirection(localDirection);
        }

        private Quaternion AverageQuaternions(List<Quaternion> rotations)
        {
            if (rotations == null || rotations.Count == 0) return Quaternion.identity;

            float x = 0, y = 0, z = 0, w = 0;
            Quaternion firstRotation = rotations[0];

            foreach (Quaternion q in rotations)
            {
                float dot = Quaternion.Dot(firstRotation, q);
                float multiplier = (dot >= 0) ? 1.0f : -1.0f;

                x += q.x * multiplier;
                y += q.y * multiplier;
                z += q.z * multiplier;
                w += q.w * multiplier;
            }

            Quaternion average = new Quaternion(x, y, z, w);
            float length = Mathf.Sqrt(average.x * average.x + average.y * average.y + average.z * average.z + average.w * average.w);

            return new Quaternion(average.x / length, average.y / length, average.z / length, average.w / length);
        }

        private Quaternion AverageWeightedQuaternions(List<WeightedQuaternion> weightedRotations)
        {
            if (weightedRotations == null || weightedRotations.Count == 0)
                return Quaternion.identity;

            float x = 0, y = 0, z = 0, w = 0;
            Quaternion firstRotation = weightedRotations[0].Rotation;

            foreach (WeightedQuaternion wq in weightedRotations)
            {
                Quaternion q = wq.Rotation;
                float weight = wq.Weight;

                float dot = Quaternion.Dot(firstRotation, q);
                float multiplier = (dot >= 0) ? 1.0f : -1.0f;
                multiplier *= weight;

                x += q.x * multiplier;
                y += q.y * multiplier;
                z += q.z * multiplier;
                w += q.w * multiplier;
            }

            float lengthSq = x * x + y * y + z * z + w * w;

            if (lengthSq < Mathf.Epsilon)
                return Quaternion.identity;

            float length = Mathf.Sqrt(lengthSq);

            return new Quaternion(x / length, y / length, z / length, w / length);
        }

        private Quaternion CalculateWeightedOffset(Vector3 worldDirection, bool left)
        {
            Transform camTransform = Camera.main.transform;
            Vector3 localDir = camTransform.InverseTransformDirection(worldDirection);

            if (Mathf.Abs(localDir.z) < 0.001f) return Quaternion.identity;

            float distanceToGrid = gridWorldOffset.z / localDir.z;
            Vector3 localHitPoint = localDir * distanceToGrid;

            Vector2 circleCenter = new Vector2(
                localHitPoint.x + gridWorldBounds.x,
                localHitPoint.y
            );

            float xIncrement = gridWorldBounds.x / (offsetGridSize.x - 1) * 2;
            float yIncrement = gridWorldBounds.y / (offsetGridSize.y - 1);

            int minX = Mathf.FloorToInt((circleCenter.x - calibrationRadius) / xIncrement);
            int maxX = Mathf.CeilToInt((circleCenter.x + calibrationRadius) / xIncrement);
            int minY = Mathf.FloorToInt((circleCenter.y - calibrationRadius) / yIncrement);
            int maxY = Mathf.CeilToInt((circleCenter.y + calibrationRadius) / yIncrement);
            List<WeightedQuaternion> rotations = new List<WeightedQuaternion>();

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (x < 0 || x >= offsetGridSize.x || y < 0 || y >= offsetGridSize.y)
                        continue;

                    Vector2 cellCenter = new Vector2(x * xIncrement, y * yIncrement);

                    float percentOccupied = CalculateCircleRectOverlap(
                        circleCenter, calibrationRadius,
                        cellCenter, xIncrement, yIncrement
                    );

                    if (percentOccupied > 0f)
                    {
                        Quaternion cellQuat = left ? _offsetGrid[x, y].AverageLeftOffset : _offsetGrid[x, y].AverageRightOffset;
                        float distance = Vector2.Distance(circleCenter, cellCenter);
                        float normalizedDistance = Mathf.Clamp01(distance / calibrationRadius);
                        float curveDropOff = dropOffCurve.Evaluate(normalizedDistance);
                        rotations.Add(new WeightedQuaternion
                        {
                            Rotation = cellQuat,
                            Weight = percentOccupied * curveDropOff
                        });
                    }
                }
            }
            return AverageWeightedQuaternions(rotations);
        }

        private float CalculateCircleRectOverlap(Vector2 circleCenter, float radius, Vector2 cellCenter, float cellWidth, float cellHeight)
        {
            float halfWidth = cellWidth * 0.5f;
            float halfHeight = cellHeight * 0.5f;

            float dx = Mathf.Max(0, Mathf.Abs(circleCenter.x - cellCenter.x) - halfWidth);
            float dy = Mathf.Max(0, Mathf.Abs(circleCenter.y - cellCenter.y) - halfHeight);
            if (dx * dx + dy * dy >= radius * radius)
                return 0f;

            float innerDx = Mathf.Abs(circleCenter.x - cellCenter.x) + halfWidth;
            float innerDy = Mathf.Abs(circleCenter.y - cellCenter.y) + halfHeight;
            if (innerDx * innerDx + innerDy * innerDy <= radius * radius)
                return 1f;

            int samplesPerAxis = 4;
            int totalSamples = samplesPerAxis * samplesPerAxis;
            int hits = 0;

            float stepX = cellWidth / samplesPerAxis;
            float stepY = cellHeight / samplesPerAxis;

            float startX = cellCenter.x - halfWidth + (stepX * 0.5f);
            float startY = cellCenter.y - halfHeight + (stepY * 0.5f);

            float sqrRadius = radius * radius;

            for (int i = 0; i < samplesPerAxis; i++)
            {
                for (int j = 0; j < samplesPerAxis; j++)
                {
                    float px = startX + i * stepX;
                    float py = startY + j * stepY;

                    float distSq = (px - circleCenter.x) * (px - circleCenter.x) +
                                   (py - circleCenter.y) * (py - circleCenter.y);

                    if (distSq <= sqrRadius) hits++;
                }
            }

            return (float)hits / totalSamples;
        }

        private struct CalibrationTarget
        {
            public Vector2Int GridLoc;
            public GameObject GameObject;

            public void Destroy()
            {
                if (!GameObject) return;
                UnityEngine.Object.Destroy(GameObject);
            }
        }

        private struct CalibrationData
        {
            public readonly Quaternion AverageLeftOffset;
            public readonly Quaternion AverageRightOffset;

            public CalibrationData(Quaternion averageLeftOffset, Quaternion averageRightOffset)
            {
                AverageLeftOffset = averageLeftOffset;
                AverageRightOffset = averageRightOffset;
            }
        }

        private struct WeightedQuaternion
        {
            public Quaternion Rotation;
            public float Weight;
        }
    }
}