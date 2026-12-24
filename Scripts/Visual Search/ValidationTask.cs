using System;
using Standard_Library;
#if UNITY_EDITOR
using Standard_Library.Editor;
#endif
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DefaultNamespace
{
    [Serializable]
    public class ValidationTask : Task
    {
        #if UNITY_EDITOR
        [Scene]
        #endif
        [SerializeField] private string sceneName;

        [SerializeField] private EyeTrackingCalibration calibrationPrefab;
        [SerializeField] private bool runCalibration;
        private EyeTrackingCalibration _calibrationInstance;
        
        protected override void PerformTask()
        {
            SceneManager.LoadScene(sceneName);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene arg0, LoadSceneMode arg1)
        {
            _calibrationInstance = Object.Instantiate(calibrationPrefab);
            _calibrationInstance.onValidationSucceeded.AddOnce(() =>
            {
                onTaskComplete?.Invoke();
                SceneManager.sceneLoaded -= OnSceneLoaded;
            });
            if (runCalibration)
            {
                _calibrationInstance.StartCalibration();
            }
            else
            {
                _calibrationInstance.StartValidation();
            }
        }
    }
}