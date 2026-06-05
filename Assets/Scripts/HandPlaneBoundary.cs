using UnityEngine;

/// <summary>
/// Enforces a plane boundary on a decoy hand using collider positions.
/// Prevents hand from passing through a Z-aligned plane, and optionally pins
/// the decoy hand to the plane when it hovers nearby so tracking jitter does
/// not show up as visible wobble against the surface.
/// </summary>
[DefaultExecutionOrder(12010)]
public class HandPlaneColliderBoundary : MonoBehaviour
{
    [Header("Hand Roots")]
    public Transform xrHandRoot;      // Reference hand (unused)
    public Transform decoyHandRoot;   // Clamped hand root

    [Header("Plane")]
    public Transform planeTransform;  // XY plane at position.z defines boundary
    public bool flipDirection = false; // Z+ blocked if true, Z- blocked if false
    public float planeSkin = 0.002f;  // Minimum distance from plane
    public float planeThickness = 0.0f; // Extra blocked region thickness

    [Header("Decoy Colliders")]
    public bool autoFindDecoyColliders = true;  // Auto-grab colliders under decoyHandRoot
    public Collider[] decoyColliders;

    [Header("Surface Stick")]
    [Tooltip("Pin the decoy hand to the plane when it's close, so XR tracking jitter does not visibly wobble the hand against the surface. Releases when the user clearly pulls away.")]
    public bool enableSurfaceStick = true;
    [Tooltip("Distance from the plane (m) at which the decoy hand begins sticking.")]
    public float stickEnterDistance = 0.020f;
    [Tooltip("Distance from the plane (m) the decoy must clear before the stick releases. Provides hysteresis vs. stickEnterDistance.")]
    public float stickReleaseDistance = 0.060f;
    [Tooltip("Outward speed along the plane normal (m/s) that immediately releases the stick, so an intentional pull-away is not held back.")]
    public float stickReleaseSpeed = 0.45f;
    [Tooltip("How quickly the decoy eases into the pinned position when first entering the stick band (Hz). Higher = snappier engage.")]
    public float stickEnterFollowHz = 18f;
    [Tooltip("How tightly the decoy is held against the plane while stuck (Hz). Lower = more planted / ignores jitter, higher = stiffer pin that follows tracking more closely.")]
    public float stickHoldFollowHz = 24f;
    [Tooltip("Outward-velocity low-pass cutoff (Hz) used for release detection. Low values ignore fast tracking jitter.")]
    public float outwardVelocityFilterHz = 8f;
    [Tooltip("Max depth (m) the hand may momentarily sink past the surface during a fast push before a firm hard-stop overrides the soft hold. Keep small (a few mm).")]
    public float maxStickPenetration = 0.004f;

    [Header("Debug")]
    public bool drawGizmos = true;
    public float gizmoSize = 0.05f;
    public Color planeColor = new Color(0.2f, 0.8f, 1f, 0.7f);

    bool _isStuck;
    float _prevSignedDist;
    bool _hasPrevSignedDist;
    float _outwardVelocitySmoothed;
    float _stickCorrection;
    bool _warnedNoColliders;

    void Awake()
    {
        if (!decoyHandRoot)
            Debug.LogWarning("[HandPlaneColliderBoundary] Decoy hand root not assigned.");

        if (!planeTransform)
            Debug.LogWarning("[HandPlaneColliderBoundary] Plane transform not assigned.");

        if (autoFindDecoyColliders && decoyHandRoot)
            decoyColliders = decoyHandRoot.GetComponentsInChildren<Collider>(true);
    }

    void OnDisable()
    {
        _isStuck = false;
        _hasPrevSignedDist = false;
        _outwardVelocitySmoothed = 0f;
        _stickCorrection = 0f;
    }

    void LateUpdate()
    {
        if (!decoyHandRoot || !planeTransform)
            return;

        // Re-resolve colliders lazily: another component (e.g. HandTextureDriver) may create
        // the decoy's bone colliders during Awake, after this component's own Awake ran.
        if ((decoyColliders == null || decoyColliders.Length == 0) && autoFindDecoyColliders)
            decoyColliders = decoyHandRoot.GetComponentsInChildren<Collider>(true);

        if (decoyColliders == null || decoyColliders.Length == 0)
        {
            if (!_warnedNoColliders)
            {
                Debug.LogWarning("[HandPlaneColliderBoundary] No decoy colliders found; surface stick/clamp disabled for this hand.", this);
                _warnedNoColliders = true;
            }
            return;
        }

        float planeZ   = planeTransform.position.z;
        float dirSign  = flipDirection ? -1f : 1f;
        float minDist  = Mathf.Max(0f, planeSkin + planeThickness);
        Vector3 planeNormal = Vector3.forward * dirSign;

        bool havePenetration = false;
        float maxPenetration = 0f;
        float minSignedDist = float.PositiveInfinity;

        for (int i = 0; i < decoyColliders.Length; i++)
        {
            Collider col = decoyColliders[i];
            if (!col || !col.enabled) continue;

            Vector3 p = col.transform.position;

            float dist = (p.z - planeZ) * dirSign;
            if (dist < minSignedDist)
                minSignedDist = dist;

            float penetration = minDist - dist;
            if (penetration > 0f && penetration > maxPenetration)
            {
                maxPenetration = penetration;
                havePenetration = true;
            }
        }

        float dt = Mathf.Max(Time.deltaTime, 1e-5f);

        // Surface stick disabled: pure hard clamp so the hand never passes through.
        if (!enableSurfaceStick)
        {
            if (havePenetration && maxPenetration > 0f)
                decoyHandRoot.position += planeNormal * maxPenetration;
            _isStuck = false;
            _hasPrevSignedDist = false;
            _outwardVelocitySmoothed = 0f;
            _stickCorrection = 0f;
            return;
        }

        // Smooth outward velocity so high-frequency tracking jitter does not falsely trigger release.
        float rawOutwardVel = _hasPrevSignedDist ? (minSignedDist - _prevSignedDist) / dt : 0f;
        float velBlend = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(0.1f, outwardVelocityFilterHz) * dt);
        _outwardVelocitySmoothed = Mathf.Lerp(_outwardVelocitySmoothed, rawOutwardVel, velBlend);
        _prevSignedDist = minSignedDist;
        _hasPrevSignedDist = true;

        // Enforce hysteresis: enter close, release further.
        float safeReleaseDistance = Mathf.Max(stickReleaseDistance, stickEnterDistance + 0.005f);

        if (_isStuck)
        {
            bool clearedReleaseBand = minSignedDist > safeReleaseDistance;
            bool pullingAway = _outwardVelocitySmoothed > stickReleaseSpeed;
            if (clearedReleaseBand || pullingAway)
                _isStuck = false;
        }
        else if (minSignedDist <= stickEnterDistance)
        {
            _isStuck = true;
        }

        // Outside the stick band: hard clamp only (never pass through), no soft hold.
        if (!_isStuck)
        {
            if (havePenetration && maxPenetration > 0f)
                decoyHandRoot.position += planeNormal * maxPenetration;
            _stickCorrection = 0f;
            return;
        }

        // While stuck, drive the closest collider toward exactly minDist using a damped
        // follow. Smoothing the Z correction (rather than snapping every frame) keeps tracking
        // noise and closest-collider switching from showing up as visible wobble, giving a
        // planted / slightly sticky feel against the surface.
        float desiredCorrection = minDist - minSignedDist; // + push out of surface, - ease toward it

        // Faster engage when far from the pin, tighter (steadier) hold once close.
        float blendHz = (Mathf.Abs(desiredCorrection) > 0.01f)
            ? stickEnterFollowHz
            : stickHoldFollowHz;
        float blend = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(1f, blendHz) * dt);

        _stickCorrection = Mathf.Lerp(_stickCorrection, desiredCorrection, blend);

        // Safety: never let the smoothed hold leave the hand sunk deeper than maxStickPenetration.
        // A genuine fast push past that depth gets a firm hard-stop instead of soft easing.
        float minAllowedSignedDist = minDist - Mathf.Max(0f, maxStickPenetration);
        if (minSignedDist + _stickCorrection < minAllowedSignedDist)
            _stickCorrection = minAllowedSignedDist - minSignedDist;

        if (Mathf.Abs(_stickCorrection) < 1e-6f)
            return;

        decoyHandRoot.position += planeNormal * _stickCorrection;

        // Keep the stored signed distance consistent with the position we just applied so
        // the next-frame outward-velocity estimate reflects XR motion, not our correction.
        _prevSignedDist += _stickCorrection;
    }

    void OnDrawGizmosSelected()
    {
        if (!drawGizmos || !planeTransform)
            return;

        Gizmos.color = planeColor;
        Vector3 origin = planeTransform.position;
        Vector3 n = (flipDirection ? Vector3.back : Vector3.forward);

        Gizmos.DrawLine(origin, origin + n * gizmoSize * 3f);
        Gizmos.DrawSphere(origin, gizmoSize * 0.15f);
        Vector3 right = Vector3.right * gizmoSize;
        Vector3 up    = Vector3.up    * gizmoSize;
        Gizmos.DrawLine(origin - right, origin + right);
        Gizmos.DrawLine(origin - up,    origin + up);
    }
}
