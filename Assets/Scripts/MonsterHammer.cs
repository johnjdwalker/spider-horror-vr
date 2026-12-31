using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Point it at a monster and pull the right trigger (keyboard: G). The monster is gone until the mod menu brings it back, or the next round.</summary>
public class MonsterHammer : OwnerHammer
{
    [SerializeField] Transform level;
    [SerializeField] LineRenderer beam;
    [SerializeField] float range = 30f;
    [Tooltip("How far beside the monster the beam may pass and still count.")]
    [SerializeField] float forgiveness = 0.6f;

    InputAction fire;

    protected override void Awake()
    {
        base.Awake();
        fire = new InputAction("Monster Hammer", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
        fire.AddBinding("<Keyboard>/g");
        fire.Enable();
    }

    void OnDestroy() => fire?.Dispose();

    protected override void Update()
    {
        base.Update();
        beam.enabled = Held;
        if (!Held) return;
        float reach = Reach();
        beam.SetPosition(0, head.position);
        beam.SetPosition(1, head.position + transform.up * reach);
        if (fire.WasPressedThisFrame()) Fire();
    }

    void Fire()
    {
        AudioSource.PlayClipAtPoint(ProceduralSounds.Clunk(), head.position);
        foreach (IMonster monster in Monsters)
        {
            if (!PointsAt(monster)) continue;
            monster.Vanish();
            game.MonsterGone();
            return;
        }
    }

    /// <summary>How far the beam goes before a wall stops it.</summary>
    float Reach()
    {
        float reach = range;
        foreach (RaycastHit hit in Physics.RaycastAll(head.position, transform.up, range, ~0, QueryTriggerInteraction.Ignore))
            if (hit.transform.IsChildOf(level)) reach = Mathf.Min(reach, hit.distance);
        return reach;
    }

    bool PointsAt(IMonster monster)
    {
        if (monster.IsGone || monster is Ghost { IsHere: false } or Mannequin { IsHere: false }) return false;
        Vector3 to = monster.Middle - head.position;
        float along = Vector3.Dot(to, transform.up);
        if (along < 0f || along > range) return false;
        if (Vector3.Cross(transform.up, to).magnitude > forgiveness * monster.Size) return false;
        foreach (RaycastHit hit in Physics.RaycastAll(head.position, to, to.magnitude - 0.3f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.transform.IsChildOf(level)) return false;
        return true;
    }
}
