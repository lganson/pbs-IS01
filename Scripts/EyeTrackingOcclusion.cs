using Standard_Library;
using UnityEngine;
using UnityEngine.SceneManagement;
using VIVE.OpenXR;

public class EyeTrackingOcclusion : Singleton<EyeTrackingOcclusion>
{
    [SerializeField] public bool occlusionEnabled = true;
    [Header("Material Settings")]
    [Tooltip("Apply ONE material here. The shader will handle the eye splitting.")]
    [SerializeField] private Material eyeOcclusionMaterial;

    [SerializeField] private Texture2D defaultTexture;
    [SerializeField] private Texture2D leftEyeTexture;
    [SerializeField] private Texture2D rightEyeTexture;
    [Header("Tracking Settings")]
    [SerializeField] private float gazeSensitivity = 1f;
    [Tooltip("Smooths out micro-eye jitter.")]
    [Range(0.01f, 1f)]
    [SerializeField] private float smoothingFactor = 0.2f;
    [SerializeField] private bool invertX = true;
    [SerializeField] private bool invertY = true;
    [SerializeField] private Vector2 uvCenterLeft = new Vector2(0.5f, 0.5f);
    [SerializeField] private Vector2 uvCenterRight = new Vector2(0.5f, 0.5f);
    [SerializeField] private float maskScale = 2f;
    [SerializeField] private OcclusionStyle occlusionStyleIndex = 0;
    private static readonly int GazeCenters = Shader.PropertyToID("_GazeCenters");
    private static readonly int MaskScaleProp = Shader.PropertyToID("_MaskScale");
    private static readonly int LeftEyeTextureProp = Shader.PropertyToID("_LeftOcclusionTexture");
    private static readonly int RightEyeTextureProp = Shader.PropertyToID("_RightOcclusionTexture");
    private static readonly int BlurRadiusProp = Shader.PropertyToID("_BlurRadius");
    private static readonly int SigmaProp = Shader.PropertyToID("_Sigma");
    private static readonly int OcclusionStyleProp = Shader.PropertyToID("_OcclusionStyle");

    private bool _rightEyeDominant;
    
    private Vector2 _currentLeftUV = new Vector2(0.5f, 0.5f);
    private Vector2 _currentRightUV = new Vector2(0.5f, 0.5f);
    private Camera _mainCamera;

    private void Start()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        //EyeTrackingManager.OnEyesUpdated?.RemoveListener(OnEyesUpdated);
        EyeTrackingManager.OnEyesUpdated?.AddListener(OnEyesUpdated);
        _mainCamera = Camera.main;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        EyeTrackingManager.OnEyesUpdated?.RemoveListener(OnEyesUpdated);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _mainCamera = Camera.main;
    }

    private void OnEyesUpdated(EyeTrackingManager.EyeData eyeData)
    {
        if (eyeOcclusionMaterial == null) return;
        if (!occlusionEnabled)
        {
            eyeOcclusionMaterial.SetTexture(LeftEyeTextureProp, defaultTexture);
            eyeOcclusionMaterial.SetTexture(RightEyeTextureProp, defaultTexture);
            return;
        }

        Vector2 targetLeft = _currentLeftUV;
        Vector2 targetRight = _currentRightUV;

        
        if (eyeData.leftEyeData.gazeData.isValid)
             targetLeft = CalculateLocalGazeUV(eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                 uvCenterLeft);
        
        if (eyeData.rightEyeData.gazeData.isValid)
             targetRight = CalculateLocalGazeUV(eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                 uvCenterRight);
        if (_rightEyeDominant)
        {
            if (eyeData.rightEyeData.gazeData.isValid)
            {
                targetRight = CalculateLocalGazeUV(eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterRight);
                targetLeft = CalculateLocalGazeUV(eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterLeft);
            }
            else if(eyeData.leftEyeData.gazeData.isValid)
            {
                targetRight = CalculateLocalGazeUV(eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterRight);
                targetLeft = CalculateLocalGazeUV(eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterLeft);
            }
        }
        else
        {
            if (eyeData.leftEyeData.gazeData.isValid)
            {
                targetRight = CalculateLocalGazeUV(eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterRight);
                targetLeft = CalculateLocalGazeUV(eyeData.leftEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterLeft);
            }
            else if (eyeData.rightEyeData.gazeData.isValid)
            {
                targetRight = CalculateLocalGazeUV(eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterRight);
                targetLeft = CalculateLocalGazeUV(eyeData.rightEyeData.gazeData.gazePose.orientation.ToUnityQuaternion(),
                    uvCenterLeft);
            }
        }
        


        _currentLeftUV = Vector2.Lerp(_currentLeftUV, targetLeft, smoothingFactor);
        _currentRightUV = Vector2.Lerp(_currentRightUV, targetRight, smoothingFactor);

        eyeOcclusionMaterial.SetVector(GazeCenters, new Vector4(_currentLeftUV.x, _currentLeftUV.y, _currentRightUV.x, _currentRightUV.y));
        eyeOcclusionMaterial.SetFloat(MaskScaleProp, maskScale);
        eyeOcclusionMaterial.SetTexture(LeftEyeTextureProp, leftEyeTexture);
        eyeOcclusionMaterial.SetTexture(RightEyeTextureProp, rightEyeTexture);
        eyeOcclusionMaterial.SetFloat(OcclusionStyleProp, (int)occlusionStyleIndex);
    }

    public void Update()
    {
        if (!occlusionEnabled && eyeOcclusionMaterial)
        {
            eyeOcclusionMaterial.SetTexture(LeftEyeTextureProp, defaultTexture);
            eyeOcclusionMaterial.SetTexture(RightEyeTextureProp, defaultTexture);
        }
    }

    private Vector2 CalculateLocalGazeUV(Quaternion eyeOrientation, Vector2 uvCenter)
    {
        eyeOrientation = Quaternion.Inverse(_mainCamera.transform.rotation) * eyeOrientation;
        Vector3 trackingForward = eyeOrientation * Vector3.forward;
        float xProjected = trackingForward.x / trackingForward.z;
        float yProjected = trackingForward.y / trackingForward.z;

        float xDirection = invertX ? -xProjected : xProjected;
        float yDirection = invertY ? -yProjected : yProjected;

        float u = uvCenter.x + (xDirection * gazeSensitivity);
        float v = uvCenter.y + (yDirection * gazeSensitivity);

        return new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
    }

    public void SetOcclusionEnabled(bool b)
    {
        occlusionEnabled = b; 
        if(b)
        {
            EyeTrackingManager.GetInstance().SetEyeTrackingEnabled(true);
            EyeTrackingManager.GetInstance().enabled = true;
        }
    }

    private enum OcclusionStyle
    {
        DefaultImage,
        TvStatic,
    }

    public void SetEyeDominance(bool rightEyeDominant)
    {
        _rightEyeDominant = rightEyeDominant;
    }

    public void SetActiveOcclusion(Texture2D activeScotoma)
    {
        leftEyeTexture = activeScotoma;
        rightEyeTexture = activeScotoma;
    }
}

