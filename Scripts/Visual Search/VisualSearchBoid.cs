using UnityEngine;

public class VisualSearchBoid : MonoBehaviour
{
    private VisualSearchSpawnManager.VisualSearchShape _shape;
    private float _shapeRadius;
    private float _minDistance;
    private float _speed;
    private Vector3 _velocity;
    private float _rotationSpeed;
    private bool _rotate;
    private Vector2 _heightRange;
    private bool _initialized = false;
    private float _currentRoll = 0f;
    private float _targetRoll = 0f;
    private float _rollTimer = 0f;
    public void InitializeBoid(VisualSearchSpawnManager.VisualSearchShape shape, float shapeRadius, Vector2 heightRange,
        float minDistance, float speed, bool rotate, float rotationSpeed)
    {
        _velocity = Random.onUnitSphere * _speed;
        _shape = shape;
        _shapeRadius = shapeRadius;
        _minDistance = minDistance * 2;
        _speed = speed;
        _initialized = true;
        _heightRange = heightRange;
        _rotate = rotate;
        _rotationSpeed =  rotationSpeed;
    }
    private void Update()
    {
        if (!_initialized) return;
        ApplySeparation();
        ApplyEdgeAvoidance();
        transform.localPosition += _velocity * Time.deltaTime;
        ConstrainToSurface();
        UpdateRotation();
    }
    private void ApplySeparation()
    {
        Collider[] results = new Collider[10];
        var size = Physics.OverlapSphereNonAlloc(transform.position, _minDistance * 1.5f, results);
        Vector3 separationForce = Vector3.zero;
        int neighborsCount = 0;

        for (int i = 0; i < size; i++)
        {
            var neighbor = results[i];
            if (neighbor.gameObject == this.gameObject) continue;

            float dist = Vector3.Distance(transform.position, neighbor.transform.position);
    
            if (dist < _minDistance && dist > 0.001f) 
            {
                Vector3 pushDir = (transform.position - neighbor.transform.position).normalized;
                separationForce += pushDir / dist; 
                neighborsCount++;
            }
        }
        if (neighborsCount > 0)
        {
            separationForce /= neighborsCount;
            Vector3 targetVelocity = separationForce.normalized * _speed;
            _velocity = Vector3.Lerp(_velocity, targetVelocity, Time.deltaTime * 2f);
        }
        else
        {
            Vector3 wander = Random.onUnitSphere * 0.1f; 
            _velocity = Vector3.Lerp(_velocity, (_velocity.normalized + wander).normalized * _speed, Time.deltaTime * 2f);
        }
    }
    private void ApplyEdgeAvoidance()
    {
        float edgeMargin = _minDistance/3; 
        Vector3 avoidanceForce = Vector3.zero;
        Vector3 pos = transform.localPosition;

        switch (_shape)
        {
            case VisualSearchSpawnManager.VisualSearchShape.Cylinder:
                if (pos.y > _heightRange.y - edgeMargin)
                {
                    float strength = 1f - ((_heightRange.y - pos.y) / edgeMargin);
                    avoidanceForce += Vector3.down * strength;
                }
                else if (pos.y < _heightRange.x + edgeMargin)
                {
                    float strength = 1f - ((pos.y - _heightRange.x) / edgeMargin);
                    avoidanceForce += Vector3.up * strength;
                }
                break;

            case VisualSearchSpawnManager.VisualSearchShape.Dome:
                if (pos.y < edgeMargin)
                {
                    float strength = 1f - (pos.y / edgeMargin);
                    avoidanceForce += Vector3.up * strength;
                }
                break;
            
            case VisualSearchSpawnManager.VisualSearchShape.Sphere:
                break;
        }

        if (avoidanceForce != Vector3.zero)
        {
            Vector3 targetVelocity = (_velocity.normalized + avoidanceForce).normalized * _speed;
            _velocity = Vector3.Lerp(_velocity, targetVelocity, Time.deltaTime * 4f); 
        }
    }
    private void ConstrainToSurface()
    {
        Vector3 pos = transform.localPosition;

        switch (_shape)
        {
            case VisualSearchSpawnManager.VisualSearchShape.Cylinder:
                Vector2 horizontalPos = new Vector2(pos.x, pos.z);
                if (horizontalPos.sqrMagnitude > 0.0001f)
                {
                    horizontalPos = horizontalPos.normalized * _shapeRadius;
                }
        
                transform.localPosition = new Vector3(
                    horizontalPos.x, 
                    Mathf.Clamp(pos.y, _heightRange.x, _heightRange.y), 
                    horizontalPos.y
                );
                break;

            case VisualSearchSpawnManager.VisualSearchShape.Sphere:
                if (pos.sqrMagnitude > 0.0001f)
                {
                    transform.localPosition = pos.normalized * _shapeRadius;
                }
                break;

            case VisualSearchSpawnManager.VisualSearchShape.Dome:
                if (pos.sqrMagnitude > 0.0001f)
                {
                    pos = pos.normalized * _shapeRadius;
                }
                pos.y = Mathf.Max(0, pos.y); 
                transform.localPosition = pos;
                break;
        }
    }
    private void UpdateRotation()
    {
        Vector3 directionToTarget = Vector3.zero;
        Vector3 pos = transform.localPosition;
    
        switch (_shape)
        {
            case VisualSearchSpawnManager.VisualSearchShape.Cylinder:
                directionToTarget = new Vector3(0, pos.y, 0) - pos;
                break;
            case VisualSearchSpawnManager.VisualSearchShape.Sphere:
            case VisualSearchSpawnManager.VisualSearchShape.Dome:
                directionToTarget = Vector3.zero - pos;
                break;
        }
    
        if (directionToTarget != Vector3.zero)
        {
            Quaternion baseRotation = Quaternion.LookRotation(directionToTarget);
            Quaternion rollRotation = Quaternion.identity;

            if (_rotate)
            {
                _rollTimer -= Time.deltaTime;
                if (_rollTimer <= 0f)
                {
                    _targetRoll = Random.Range(0f, 360f);
                    _rollTimer = Random.Range(0.5f, 1.5f); 
                }
                _currentRoll = Mathf.LerpAngle(_currentRoll, _targetRoll, Time.deltaTime * _rotationSpeed);
            
                rollRotation = Quaternion.Euler(0, 0, _currentRoll);
            }

            transform.localRotation = baseRotation * rollRotation;
        }
    }

    

   
}
