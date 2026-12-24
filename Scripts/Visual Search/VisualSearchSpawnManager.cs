using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Serialization;
using Random = System.Random;
//Implements a variation of this algorithm https://www.cs.ubc.ca/~rbridson/docs/bridson-siggraph07-poissondisk.pdf

[Serializable]
public class VisualSearchSpawnManager : MonoBehaviour
{
    [Header("Shape Configuration")]
    [SerializeField] private VisualSearchShape searchShape;
    [Range(3,25)]
    [SerializeField] private float shapeRadius;
    [SerializeField, Tooltip("Only matter for shapes that have a height (not spheres)")] private float shapeHeight;
    [SerializeField, Tooltip("x min, x max, y min, y max")] 
    private Vector4 targetSpawnAngleDeg;
    [Range(0,360)]
    [SerializeField] private float maxAngleDeg;

    [Header("Spawn Configuration")] 
    [SerializeField, Tooltip("This doesn't actually change values just for labels")] private SearchDensity searchDensity;
    [SerializeField] private Vector3 shapeOffset;
    [SerializeField] private Vector3 shapeRotation;
    [SerializeField] private int objectOffset;
    [SerializeField] private bool enableMovement;
    [SerializeField] private SpawnObject[] spawnPrefabs;
    [SerializeField] private bool generateBackgroundShell;
    [SerializeField] private Material bgMaterial;
    [SerializeField] private float bgScale = 2f;
    [Header("Generation Settings")]
    [SerializeField] private float searchRadiusMin = 1;
    [SerializeField] private float searchRadMax = 3;
    [Range(1,2500)]
    [SerializeField] private int maxObjects = 100;
    [Range(2, 25)] 
    [SerializeField, Tooltip("If object count is less than max objects divided by this factor retry")] private int retryFactor = 2;
    [Range(1,250)]
    [SerializeField] private int maxNumberOfRetries = 5;
    [Range(1,100)]
    [SerializeField] private int maxNumberOfFailures = 30;
    [SerializeField] private int maxIterations = 10000;
    [SerializeField] private bool seeded;
    [SerializeField] private int generationSeed;
    private GameObject _spawnedObjectParent;
    private GameObject _target;
    private GameObject _backgroundShell;
    private float _timeStart;
    private const int HeadsetFOV = 70;
    public enum SearchDensity
    {
        High,
        Medium,
        Low,
        Single
    }

    public void OnDestroy()
    {
        ClearSpawnedObjects();
    }

    [ContextMenu("Generate Random Objects")]
    private void GenerateSpawns()
    {
        ClearSpawnedObjects();
        if(!seeded) generationSeed = UnityEngine.Random.Range(0, 1000000);
        GenerateSpawns(generationSeed, objectOffset,enableMovement, 0);
    }

    public void SetBackgroundShellRotation(Vector3 rotation)
    {
        if (_backgroundShell)
        {
            _backgroundShell.transform.rotation = Quaternion.Euler(rotation);
        }
    }
    public async Task GenerateSpawns(bool movementEnabled, bool forceTargetOutOfView = false, bool forceClearObjects = false)
    {
        if(forceClearObjects) ClearSpawnedObjects();
        if(!seeded) generationSeed = UnityEngine.Random.Range(0, 1000000);
        await GenerateSpawns(generationSeed, objectOffset,movementEnabled, 0, forceTargetOutOfView);
    }
    [ContextMenu("Destroy Spawns")]
    public void ClearSpawnedObjects()
    {
        if (!_spawnedObjectParent) return;
        foreach (Transform child in _spawnedObjectParent.transform)
        {
            Destroy(child.gameObject);
        }
        Destroy(_spawnedObjectParent);
        if(_backgroundShell) Destroy(_backgroundShell);
        _spawnedObjectParent = null;
    }
    public void ClearSpawnedObjects(bool destroyShell)
    {
        if (!_spawnedObjectParent) return;
        foreach (Transform child in _spawnedObjectParent.transform)
        {
            Destroy(child.gameObject);
        }
        Destroy(_spawnedObjectParent);
        if(_backgroundShell && destroyShell) Destroy(_backgroundShell);
        _spawnedObjectParent = null;
    }
    public async Task GenerateSpawns(int seed, int spawnObjectOffset, bool movementEnabled, int iteration, bool forceTargetOutOfView = false)
    {
        int GetRandomObj(Random random)
        {
            return (random.Next(1, spawnPrefabs.Length) + spawnObjectOffset) % spawnPrefabs.Length;
        }
        bool HasConflict(List<SpawnPosition> spawnObjects, SpawnPosition targetSpawn, Vector2Int gridSize)
        {
            foreach (SpawnPosition spawnObject in spawnObjects)
            {
                if (targetSpawn.TooClose(spawnObject,gridSize,searchShape, shapeRadius, maxAngleDeg)) return true;
            }
            return false;
        }
        
        if(iteration == 0) _timeStart = Time.time;
        
        if (iteration > maxNumberOfRetries)
        {
            Debug.LogWarning("Ran out of retry attempts");
            throw new Exception("Ran out of retry attempts");
        }
        
        GameObject parent = new GameObject
        {
            transform =
            {
                position = shapeOffset,
                rotation = Quaternion.Euler(shapeRotation.x, shapeRotation.y, shapeRotation.z)
            },
            name = "Visual Search Parent",
            
        };
        _spawnedObjectParent = parent;
        bool complete = true;
        float cellSize = searchRadiusMin / (float)Math.Sqrt(2);
        float domainWidth = GetShapeWidth();
        float domainHeight = GetShapeHeight();
        int gridWidth = Mathf.CeilToInt(domainWidth / cellSize);
        int gridHeight = Mathf.CeilToInt(domainHeight / cellSize);
        Vector2Int gridDimensions = new Vector2Int(gridWidth, gridHeight);
        List<SpawnPosition> spawns = new List<SpawnPosition>();
        Random rand = new Random(seed);

        void CreateFirstSpawn()
        {
            int midPointX = Mathf.RoundToInt(gridWidth / 2f);
            int midPointY = Mathf.RoundToInt(gridHeight / 2f);
            float maxTravelX = gridWidth / 2f;
            float maxTravelY = gridHeight / 2f;
        
            int minOffsetX = Mathf.RoundToInt(maxTravelX * Mathf.Clamp(Mathf.Abs(targetSpawnAngleDeg.x) / maxAngleDeg, 0f, 1f));
            int maxOffsetX = Mathf.RoundToInt(maxTravelX * Mathf.Clamp(Mathf.Abs(targetSpawnAngleDeg.y) / maxAngleDeg, 0f, 1f));

            int minOffsetY = Mathf.RoundToInt(maxTravelY * Mathf.Clamp(Mathf.Abs(targetSpawnAngleDeg.z) / maxAngleDeg, 0f, 1f));
            int maxOffsetY = Mathf.RoundToInt(maxTravelY * Mathf.Clamp(Mathf.Abs(targetSpawnAngleDeg.w) / maxAngleDeg, 0f, 1f));

            int safeMinOffsetX = Mathf.Min(minOffsetX, maxOffsetX);
            int safeMaxOffsetX = Mathf.Max(minOffsetX, maxOffsetX);
            int safeMinOffsetY = Mathf.Min(minOffsetY, maxOffsetY);
            int safeMaxOffsetY = Mathf.Max(minOffsetY, maxOffsetY);

            int chosenOffsetX = rand.Next(safeMinOffsetX, safeMaxOffsetX + 1);
            int chosenOffsetY = rand.Next(safeMinOffsetY, safeMaxOffsetY + 1);

            int flipX = rand.Next(0, 2) == 0 ? 1 : -1;
            int flipY = rand.Next(0, 2) == 0 ? 1 : -1;

            int xCoord = midPointX + (chosenOffsetX * flipX);
            int yCoord = midPointY + (chosenOffsetY * flipY);

            xCoord = Mathf.Clamp(xCoord, 0, gridWidth - 1);
            yCoord = Mathf.Clamp(yCoord, 0, gridHeight - 1);
        
            spawns.Add(new SpawnPosition(spawnPrefabs[spawnObjectOffset % spawnPrefabs.Length], xCoord, yCoord));
        }
        if(!forceTargetOutOfView) CreateFirstSpawn();
        else
        {
            bool targetValid = false;
            Transform cam = Camera.main.transform;
            while (!targetValid)
            {
                CreateFirstSpawn();
                Vector3 spawnPos = ConvertTo3D(spawns[0].Position, gridDimensions, searchShape, shapeRadius, maxAngleDeg);
                if (!TargetInView(spawnPos, cam, HeadsetFOV)) targetValid = true;
                else spawns.RemoveAt(0);
            }
        }
        //1 indicates target spawn object
        //anything > 1 indicates something from the distractor prefabs list
        int spawnedObjIndex = 0;
        await Task.Run(() =>
        {
            while (spawns.Count < maxObjects && iteration < maxIterations && spawnedObjIndex < spawns.Count)
            {
                if (spawnPrefabs.Length < 2) Debug.LogError("Not enough spawn prefabs to create a distribution. Minimum of 2 required.");
                int failures = 0;
                while (failures < maxNumberOfFailures)
                {
                    SpawnPosition spawn = spawns[spawnedObjIndex];
                    iteration++;
                    float searchRad = (float)rand.NextDouble() * (searchRadMax - searchRadiusMin) + searchRadiusMin;
                    float radius = (float)(rand.NextDouble())*searchRad + searchRad; //get rad between minDist and 2*minDist
                    float angle = (float)(rand.NextDouble())*2*Mathf.PI; //0-2Pi
                    Vector2 candidate2D =  new Vector2(spawn.Position.x, spawn.Position.y) * cellSize + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    candidate2D.x = (candidate2D.x % domainWidth + domainWidth) % domainWidth;

                    if (candidate2D.y < 0 || candidate2D.y >= domainHeight) {
                        failures++;
                        continue;
                    }
                    int cGridX = Mathf.FloorToInt(candidate2D.x/cellSize);
                    int cGridY = Mathf.FloorToInt(candidate2D.y/cellSize);
                    
                    if (cGridX >= gridWidth) cGridX = gridWidth - 1;
                    if (cGridY >= gridHeight) cGridY = gridHeight - 1;
                    int spawnObjIndex = GetRandomObj(rand);
                    SpawnObject distractorPrefab = spawnPrefabs[spawnObjIndex];
                    SpawnPosition nextSpawn = new SpawnPosition(distractorPrefab, cGridX, cGridY);
                    
                    if (HasConflict(spawns, nextSpawn, gridDimensions))
                    {
                        //Debug.Log("Conflict");
                        failures++;
                        continue;
                    }

                    //failures++;
                    spawns.Add(nextSpawn);
                }
                if (spawnedObjIndex >= spawns.Count)
                {
                    break;
                }
                spawnedObjIndex++;
            }
            if (spawns.Count < maxObjects / retryFactor)
            {
                ClearSpawnedObjects();
                seed = rand.Next();
                _ = GenerateSpawns(seed, spawnObjectOffset,movementEnabled, iteration + 1);
                complete = false;
            }
        });
        Debug.Log(spawns + " " + complete);
        if (complete)
        {
            Debug.Log("Time to generate: " + (Time.time - _timeStart));
            InstantiateSpawns(parent.transform, spawns, gridDimensions, movementEnabled, rand, spawnObjectOffset);
        }
    }
    
    public void InstantiateSpawns(Transform parent, List<SpawnPosition> spawns, Vector2Int gridDimensions, bool movementEnabled, Random random, int spawnObjOffset)
    {
        foreach (SpawnPosition spawn in spawns)
        {
            Vector3 spawnPos = ConvertTo3D(spawn.Position, gridDimensions, searchShape, shapeRadius, maxAngleDeg);
            Vector3 directionToTarget = Vector3.zero;
            switch (searchShape)
            {
                case VisualSearchShape.Cylinder:
                    Vector3 centerAxisPoint = new Vector3(0, spawnPos.y, 0);
                    directionToTarget = centerAxisPoint - spawnPos;
                    break;
                case VisualSearchShape.Sphere:
                case VisualSearchShape.Dome:
                    directionToTarget = Vector3.zero - spawnPos;
                    break;
            }
            
            Quaternion baseRotation = Quaternion.LookRotation(directionToTarget);
            double randomRollAngle = random.NextDouble()*360;
            Quaternion randomRoll = Quaternion.identity;
            if (spawn.SpawnObject.RandomRotation) randomRoll = Quaternion.Euler(0, 0, (float)randomRollAngle);
            Quaternion finalRotation = baseRotation * randomRoll;
            GameObject go = UnityEngine.Object.Instantiate(spawn.SpawnObject.Prefab, parent);
            go.transform.localPosition = spawnPos;
            go.transform.localRotation = finalRotation;
            if (movementEnabled)
            {
                VisualSearchBoid boid = go.AddComponent<VisualSearchBoid>();
                float minHeight = shapeOffset.y;
                float maxHeight = shapeOffset.y + shapeHeight;
                switch (searchShape)
                {
                    case VisualSearchShape.Sphere:
                        minHeight = shapeOffset.y - shapeRadius;
                        maxHeight = shapeOffset.y + shapeRadius;
                        break;
                    case VisualSearchShape.Dome:
                        maxHeight = shapeOffset.y + shapeRadius;
                        break;
                }
                
                
                boid.InitializeBoid(searchShape, shapeRadius, new Vector2(minHeight, maxHeight), 
                    spawn.SpawnObject.Speed, spawn.SpawnObject.MinDistance, spawn.SpawnObject.RandomRotation, spawn.SpawnObject.RotationSpeed);
            }

            if (spawn.SpawnObject.Prefab == spawnPrefabs[spawnObjOffset % spawnPrefabs.Length].Prefab)
            {
                _target = go;
            }
            // if (go.name.Contains(spawnPrefabs[spawnObjOffset%spawnPrefabs.Length].Prefab.name))
            // {
            //     _target = go;
            // }
            //else
            //{ 
            //  Debug.Log(go.name + " " + spawnPrefabs[spawnObjOffset%spawnPrefabs.Length].Prefab.name);
            //}
            
        }
        if (generateBackgroundShell && bgMaterial != null)
        {
            if (_backgroundShell != null)
            {
                if (bgMaterial == _backgroundShell.GetComponent<MeshRenderer>().material)
                {
                    Debug.Log("Spawn Count: " + spawns.Count);
                    return;
                }
                else
                {
                    Destroy(_backgroundShell);
                }
            }
            GameObject shell = null;
            if (searchShape == VisualSearchShape.Cylinder)
            {
                shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                // Unity default cylinder is 2 units tall, 1 unit radius. Adjust accordingly:
                shell.transform.localScale = new Vector3(shapeRadius * 2, shapeHeight*2, shapeRadius * 2)*bgScale;
                shell.transform.position += new Vector3(0, shapeHeight / 2, 0);
            }
            else if (searchShape == VisualSearchShape.Sphere || searchShape == VisualSearchShape.Dome)
            {
                shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                // Unity default sphere is 1 unit radius
                shell.transform.localScale = new Vector3(shapeRadius * 2, shapeRadius * 2, shapeRadius * 2)*bgScale;
            }

            if (shell != null)
            {
                shell.name = "Background Shell";
                // Remove the collider so it doesn't interfere with raycasts/physics
                Destroy(shell.GetComponent<Collider>());
        
                shell.GetComponent<Renderer>().material = bgMaterial;
                _backgroundShell = shell;
                _backgroundShell.transform.position = parent.transform.position;
            }
        }
        Debug.Log("Spawn Count: " + spawns.Count);
    }

    public static void InstantiateSpawnsWithShape(Transform parent, List<SpawnPosition> spawns, Vector2Int gridDimensions, VisualSearchShape searchShape, float shapeRadius, float shapeHeight, float maxAngleDeg)
    {
        foreach (SpawnPosition spawn in spawns)
        {
            Vector3 spawnPos = ConvertTo3D(spawn.Position, gridDimensions, searchShape, shapeRadius, maxAngleDeg);
            Vector3 directionToTarget = Vector3.zero;
            switch (searchShape)
            {
                case VisualSearchShape.Cylinder:
                    Vector3 centerAxisPoint = new Vector3(0, spawnPos.y, 0);
                    directionToTarget = centerAxisPoint - spawnPos;
                    break;
                case VisualSearchShape.Sphere:
                case VisualSearchShape.Dome:
                    directionToTarget = Vector3.zero - spawnPos;
                    break;
            }
            
            GameObject go = UnityEngine.Object.Instantiate(spawn.SpawnObject.Prefab, parent);
            go.transform.localPosition = spawnPos;
            go.transform.localRotation = Quaternion.LookRotation(directionToTarget);
        }
    }
    
    
    public float GetShapeWidth()
    {
        switch (searchShape)
        {
            case VisualSearchShape.Cylinder:
            case VisualSearchShape.Sphere:
            case VisualSearchShape.Dome:
                return shapeRadius * GetMaxAngleRads(maxAngleDeg);
        }
        return 0f;
    }
    public float GetShapeHeight()
    {
        switch (searchShape)
        {
            case VisualSearchShape.Cylinder:
                return shapeHeight;
            case VisualSearchShape.Sphere:
            case VisualSearchShape.Dome:
                return shapeRadius * 2f * Mathf.PI; //Keep height constant regardless of angle bc otherwise it doesn't look like a sphere
        }
        return 0f;
    }
    public void SetSeeded(bool b)
    {
        seeded = b;
    }
    public float GetRadius()
    {
        return shapeRadius;
    }
    public GameObject GetTarget()
    {
        return _target;
    }
    private static float GetMaxAngleRads(float maxAngleDeg)
    {
        return Mathf.PI * maxAngleDeg/180;
    } 
    public enum VisualSearchShape
    {
        Sphere,
        Cylinder,
        Dome,
    }
    private static Vector3 ConvertTo3D(Vector2Int pos, Vector2Int gridSize, VisualSearchShape shapeType, float shapeRadius, float maxAngleDeg)
    {
        float totalSpanRad = GetMaxAngleRads(maxAngleDeg);
        float normalizedOffset = ((float)pos.x / gridSize.x) - 0.5f;
        float lon = normalizedOffset * totalSpanRad + Mathf.PI/2f;
        float lat = ((float)pos.y / gridSize.y) * Mathf.PI;      
        switch (shapeType)
        {
            case VisualSearchShape.Cylinder:

                float x = shapeRadius * Mathf.Cos(lon);
                float z = shapeRadius * Mathf.Sin(lon);
                float y = pos.y; 

                return new Vector3(x, y, z);
        
            case VisualSearchShape.Dome:
        
                x = -shapeRadius * Mathf.Sin(lat) * Mathf.Cos(lon);
                y = Mathf.Abs(shapeRadius * Mathf.Cos(lat));
                z = shapeRadius * Mathf.Sin(lat) * Mathf.Sin(lon);

                return new Vector3(x, y, z);
            
            case VisualSearchShape.Sphere:
                x = -shapeRadius * Mathf.Sin(lat) * Mathf.Cos(lon);
                y = shapeRadius * Mathf.Cos(lat);
                z = shapeRadius * Mathf.Sin(lat) * Mathf.Sin(lon);

                return new Vector3(x, y, z);
        }
        return Vector3.zero;
    }

    public struct SpawnPosition
    {
        public readonly SpawnObject SpawnObject;
        public readonly Vector2Int Position;
        public SpawnPosition(SpawnObject spawnObject, int xPos, int yPos)
        {
            SpawnObject = spawnObject;
            Position = new Vector2Int(xPos, yPos);
        }

        public bool TooClose(SpawnPosition spawnPosition, Vector2Int gridSize, VisualSearchShape searchShape,float shapeRadius, float maxAngleDeg)
        {
            Vector3 p1 = ConvertTo3D(this.Position, gridSize, searchShape, shapeRadius,maxAngleDeg);
            Vector3 p2 = ConvertTo3D(spawnPosition.Position, gridSize, searchShape, shapeRadius,maxAngleDeg);

            float maxMinDistance = Mathf.Max(SpawnObject.MinDistance, spawnPosition.SpawnObject.MinDistance);
        
            float squaredDistance = (p1 - p2).sqrMagnitude;
            return squaredDistance < (maxMinDistance * maxMinDistance);
        }
    }
    [Serializable]
    public struct SpawnObject
    {
        [field:SerializeField] public GameObject Prefab { get; private set; }
        [field:SerializeField] public float MinDistance { get; private set; }
        [field:SerializeField] public bool RandomRotation { get; private set; }
        [Range(0,5)]
        [field:SerializeField] public float Speed { get; private set; }
        [field:SerializeField] public float RotationSpeed { get; private set; }
        public SpawnObject(GameObject prefab) 
        {
            Prefab = prefab;
            MinDistance = 0;
            RandomRotation = false;
            Speed = 0;
            RotationSpeed = 0;
        }
    }


    public int GetSeed()
    {
        return generationSeed;
    }

    public void SetSpawnObjectOffset(int offset)
    {
        objectOffset = offset;
    }

    public VisualSearchShape GetShape()
    {
        return searchShape;
    }

    public List<GameObject> GetSpawns()
    {
        if (!_spawnedObjectParent) throw new Exception("Shape has not been generated yet.");
        List<GameObject> spawns = new List<GameObject>();
        foreach(Transform t in _spawnedObjectParent.transform)
        {
            spawns.Add(t.gameObject);
        }
        return spawns;
    }

    public void EnableSpawnsVisible(bool b)
    {
        foreach (Transform t in _spawnedObjectParent.transform)
        {
            t.gameObject.SetActive(b);
        }
    }

    public SearchDensity GetDensity()
    {
        return searchDensity;
    }

    public void SetBackgroundMaterial(Material bg)
    {
        bgMaterial = bg;
    }

    private bool TargetInView(Vector3 targetPos, Transform cam, int fov)
    {
        Vector3 directionToTarget = (targetPos - cam.position).normalized;
        
        float angle = Vector3.Angle(cam.transform.forward, directionToTarget);
        
        float halfFovThreshold = 0.5f * fov + 10f;
        return angle < halfFovThreshold;
    }
}
