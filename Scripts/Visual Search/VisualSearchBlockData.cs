using System;
using System.Collections.Generic;
using Standard_Library;
using UnityEngine;
using UnityEngine.Serialization;


namespace DefaultNamespace
{
    [Serializable]
    public class VisualSearchBlockData : BlockData
    {
        public List<ConditionData> conditions = new List<ConditionData>();
        public bool scotomaActive;
    }
    [Serializable]
    public class ConditionData
    {
        public string generatorPrefabName;
        public string shape;
        public float shapeRadius;
        public bool inView;
        public string density;
        public float trialTimeStart;
        public string targetName;
        public bool timedOut = false;
        public int seed;
        public float objectEnterViewTime;
        public int numTimesObjEnterView;
        public float triggerPressedTime1;
        public float triggerPressedTime2;
        public float sinceFirstViewReactionTime;
        public float sinceLastViewReactionTime;
        public float overallReactionTime;
        public float indicatorTime;
        public string trigger1HeadMovementState;
        public Vector3 initialTargetPosition;
        public Vector3 initialTargetRotation;
        public Vector3 finalTargetPosition;
        public Vector3 finalTargetRotation;
        public Vector3 pointerGuessLocation;
        public float pointerDistanceToTarget;
        public string handUsed;
        public InputDevicePositionData startPosition;
        public InputDevicePositionData trigger1Position;
        public InputDevicePositionData trigger2Position;
        public List<MissEvent> missEvents = new List<MissEvent>();
        public Dictionary<float, HeadMovementData> headMovementSeries = new Dictionary<float, HeadMovementData>();
        public float timeHeadScanning;
        public float timeHeadStatic;
        //rt 
        //overall rt
        //indicator time
    }
    [Serializable]
    public class MissEvent
    {
        public float time;
        public float duration;
        public MissEvent(float time, float duration)
        {
            this.time = time;
            this.duration = duration;
        }
    }
    [Serializable]
    public struct HeadMovementData
    {
        public string headMovementState;
        public float angularVelocityDeg;
        public Quaternion headRotation;
        public Vector3 headPosition;
        public HeadMovementData(HeadMovementState headMovementState, float angularVelocityDeg,  Quaternion headRotation, Vector3 headPosition)
        {
            this.headMovementState = headMovementState.ToString();
            this.angularVelocityDeg = angularVelocityDeg;
            this.headRotation = headRotation;
            this.headPosition = headPosition;
        }
    }
}