using System.Collections.Generic;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The owner's revolver from the mod menu. It sits in the right hand on every map and shoots players, in the safe room too.
/// Whoever is hit drops, and wakes up again like after a monster. Nobody but the owner can take it out, and the host checks that.
/// </summary>
public class OwnerGun : MonoBehaviour
{
    const float Reach = 45f, PerShot = 0.3f;
    static readonly Vector3 Handle = new Vector3(0f, -0.05f, -0.085f), Muzzle = new Vector3(0f, 0.0385f, 0.26f);

    [SerializeField] HorrorGame game;
    [SerializeField] MonsterMode monster;
    [SerializeField] Transform rightHand;
    [SerializeField] GameObject gun;
    [SerializeField] Light flash;

    readonly Dictionary<ulong, GameObject> others = new Dictionary<ulong, GameObject>();
    InputAction fire;
    AudioSource sound;
    AudioClip bang;
    float nextShot, flashUntil, kick;
    bool wanted;

    public bool Wanted => wanted;
    /// <summary>In the hand right now. Roulette and racing need the hands themselves, and the sandbox has its own guns.</summary>
    public bool IsOut => wanted && Coop.MyRole == Coop.Role.Owner && !monster.IAmMonster && !game.IsDown && !game.IsOver && !Busy && !CoopLevel.Current.Sandbox.GunOut;
    static bool Busy => CoopLevel.Current.Roulette.Running || CoopLevel.Current.Race.Running;

    void Awake()
    {
        gun.SetActive(false);
        flash.enabled = false;
        fire = new InputAction("Fire Owner Gun", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
        fire.AddBinding("<Keyboard>/t");
        fire.Enable();
        sound = gun.transform.parent.gameObject.AddComponent<AudioSource>();
        bang = ProceduralSounds.Bang();
        Application.onBeforeRender += Carry;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= Carry;
        fire.Dispose();
    }

    public void Switch() => wanted = !wanted;

    void Update()
    {
        kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 5f);
        if (gun.activeSelf != IsOut) gun.SetActive(IsOut);
        if (flash.enabled && Time.time > flashUntil) flash.enabled = false;
        if (IsOut && Time.time >= nextShot && fire.WasPressedThisFrame()) Fire();
        ShowOthers();
    }

    /// <summary>Just before the picture is made, so that it doesn't lag behind the hand.</summary>
    void Carry()
    {
        if (this != null && gun.activeSelf) Place(gun.transform, rightHand.position, rightHand.rotation * Quaternion.Euler(-14f * kick, 0f, 0f));
    }

    static void Place(Transform what, Vector3 hand, Quaternion turn) => what.SetPositionAndRotation(hand - turn * Vector3.Scale(Handle, what.localScale), turn);

    public void Fire()
    {
        nextShot = Time.time + PerShot;
        kick = 1f;
        Place(gun.transform, rightHand.position, rightHand.rotation);
        Vector3 from = gun.transform.TransformPoint(Muzzle), way = gun.transform.forward;
        Bang(from, way);
        UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand).SendHapticImpulse(0u, 1f, 0.08f);
        RemotePlayer hit = Along(from, way);
        if (Coop.Online) Coop.OwnerShoots(hit);
        if (hit != null) game.Tell($"You shot {Coop.NameOf(hit.Id)}");
    }

    /// <summary>The first player the bullet meets before it meets a wall.</summary>
    RemotePlayer Along(Vector3 from, Vector3 way)
    {
        float wall = Reach;
        foreach (RaycastHit thing in Physics.RaycastAll(from, way, Reach, ~0, QueryTriggerInteraction.Ignore))
            if (thing.distance < wall && thing.collider.GetComponentInParent<XROrigin>() == null && thing.collider.GetComponentInParent<RemotePlayer>() == null && thing.rigidbody == null) wall = thing.distance;
        RemotePlayer[] alive = Coop.Others.Where(p => p != null && !p.IsDown).ToArray();
        for (float far = 0f; far < wall; far += 0.05f)
            foreach (RemotePlayer player in alive)
                if (player.IsHit(from + way * far, 0.03f)) return player;
        return null;
    }

    void Bang(Vector3 at, Vector3 way)
    {
        flash.transform.position = at + way * 0.08f;
        flash.enabled = true;
        flashUntil = Time.time + 0.045f;
        AudioSource.PlayClipAtPoint(bang, at, 0.9f);
    }

    /// <summary>The owner fired on their own headset.</summary>
    public void Heard(ulong shooter)
    {
        RemotePlayer who = Coop.Others.FirstOrDefault(p => p.Id == shooter);
        if (who != null) Bang(who.HandAt(1).position + who.HandAt(1).forward * 0.2f, who.HandAt(1).forward);
    }

    void ShowOthers()
    {
        // In the sandbox and at the table their guns are already shown
        bool here = !Busy && !CoopLevel.Current.Sandbox.Running;
        foreach (RemotePlayer other in Coop.Others)
        {
            bool has = here && !other.IsMonster && !other.IsDown && other.IsOwner && other.GunHand == 2;
            others.TryGetValue(other.Id, out GameObject shown);
            if (has && shown == null)
            {
                shown = others[other.Id] = Instantiate(gun, gun.transform.parent);
                shown.SetActive(true);
            }
            else if (!has && shown != null) Destroy(shown);
            if (has) Place(shown.transform, other.HandAt(1).position, other.HandAt(1).rotation);
        }
        if (others.Count == 0) return;
        foreach (ulong gone in others.Keys.Where(id => !Coop.Others.Any(p => p.Id == id)).ToArray())
        {
            if (others[gone] != null) Destroy(others[gone]);
            others.Remove(gone);
        }
    }
}
