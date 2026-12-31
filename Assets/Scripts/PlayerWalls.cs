using UnityEngine;

/// <summary>
/// Keeps the player's head out of walls. A headset, or the simulator's W A S D keys, can move the head
/// anywhere, so when it would pass through something solid the whole player is pushed back instead.
/// Also undoes sudden jumps in tracking, and brings the player back if they ever end up with no floor below.
/// </summary>
[DefaultExecutionOrder(-50)] // before the body is posed
public class PlayerWalls : MonoBehaviour
{
    [SerializeField] Transform eyes;
    [SerializeField] Transform level;
    [SerializeField] float headRadius = 0.18f;
    [Tooltip("A longer jump than this in one frame is a teleport, which is allowed.")]
    [SerializeField] float teleportDistance = 2f;

    [Tooltip("The headset cannot really move this far in one frame, so it has started tracking or been recentered.")]
    [SerializeField] float trackingJump = 0.5f;

    readonly RaycastHit[] hits = new RaycastHit[16];
    CharacterController controller;
    Vector3 lastSafe, lastHead, lastFloor;

    void Awake() => controller = GetComponentInChildren<CharacterController>();

    void OnEnable()
    {
        lastSafe = eyes.position;
        lastHead = HeadInRig();
        lastFloor = new Vector3(lastSafe.x, transform.position.y, lastSafe.z);
    }

    Vector3 HeadInRig()
    {
        Vector3 head = transform.InverseTransformPoint(eyes.position);
        head.y = 0f;
        return head;
    }

    void LateUpdate()
    {
        // Where the player stands in their real room must not decide where they are in the level.
        Vector3 head = HeadInRig();
        Vector3 jump = head - lastHead;
        lastHead = head;
        if (jump.magnitude > trackingJump) Shift(-transform.TransformVector(jump));

        StayOutOfWalls();

        if (FloorBelow(out float floor))
        {
            if (GorillaMove.Active || Mathf.Abs(transform.position.y - floor) < 0.3f) lastFloor = new Vector3(eyes.position.x, floor, eyes.position.z);
            return;
        }
        Vector3 back = lastFloor - eyes.position;
        back.y = lastFloor.y + 0.05f - transform.position.y;
        Shift(back);
        lastSafe = eyes.position;
        Debug.Log($"[Horror] Player had no floor, put back at {lastFloor}");
    }

    bool FloorBelow(out float height)
    {
        height = float.NegativeInfinity;
        int count = Physics.RaycastNonAlloc(eyes.position, Vector3.down, hits, 20f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i].transform.IsChildOf(level)) height = Mathf.Max(height, hits[i].point.y);
        return height > float.NegativeInfinity;
    }

    void Shift(Vector3 by)
    {
        // A character controller ignores being moved from outside while it is on.
        bool wasOn = controller != null && controller.enabled;
        if (wasOn) controller.enabled = false;
        transform.position += by;
        if (wasOn) controller.enabled = true;
    }

    void StayOutOfWalls()
    {
        Vector3 wanted = eyes.position;
        Vector3 move = wanted - lastSafe;
        move.y = 0f;
        if (move.magnitude > teleportDistance)
        {
            lastSafe = wanted;
            return;
        }

        // Walk from the last good place towards the new one, sliding along whatever is in the way.
        Vector3 at = new Vector3(lastSafe.x, wanted.y, lastSafe.z);
        for (int slide = 0; slide < 3 && move.sqrMagnitude > 1e-8f; slide++)
        {
            Vector3 direction = move.normalized;
            if (!Blocked(at, direction, move.magnitude, out RaycastHit wall))
            {
                at += move;
                break;
            }
            float free = Mathf.Max(0f, wall.distance - 0.01f);
            at += direction * free;
            Vector3 normal = Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized;
            move = Vector3.ProjectOnPlane(move - direction * free, normal);
        }

        Vector3 push = at - wanted;
        push.y = 0f;
        lastSafe = at;
        if (push.sqrMagnitude < 1e-8f) return;
        Shift(push);
    }

    bool Blocked(Vector3 from, Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        int count = Physics.SphereCastNonAlloc(from, headRadius, direction, hits, distance + 0.01f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.distance <= 0f || !hit.transform.IsChildOf(level)) continue;
            if (Mathf.Abs(hit.normal.y) > 0.9f || found && hit.distance >= nearest.distance) continue;
            nearest = hit;
            found = true;
        }
        if (found) return true;

        // The sphere cannot see a wall it already touches, so look with a thin ray as well.
        count = Physics.RaycastNonAlloc(from, direction, hits, distance + 0.1f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (!hit.transform.IsChildOf(level) || Mathf.Abs(hit.normal.y) > 0.9f) continue;
            hit.distance = Mathf.Max(0f, hit.distance - 0.1f);
            if (found && hit.distance >= nearest.distance) continue;
            nearest = hit;
            found = true;
        }
        return found;
    }
}
