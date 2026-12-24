using System;
using Standard_Library;
using UnityEngine;
using UnityEngine.SceneManagement;
[Serializable]
public class VisualSearchHandCheck : HandCheckTask
{
    [Header("Visual Search Hand Check Settings")]
    [SerializeField] private bool occlusionEnabled;

    [SerializeField] private Texture2D activeScotoma;
    public override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        //Unity.XR.OpenVR..ShowDashboard("com.htc.vive.eyecalibration");
        base.OnSceneLoaded(scene, mode);
        EyeTrackingManager.GetInstance().SetEyeTrackingEnabled(true);
        EyeTrackingOcclusion.GetInstance().SetOcclusionEnabled(occlusionEnabled);
        if(occlusionEnabled) EyeTrackingOcclusion.GetInstance().SetActiveOcclusion(activeScotoma);
    }
}
