using System.Linq;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Someone for the monster to hunt when there are no friends about. Wanders, and runs when the monster comes close.</summary>
public class Bot : MonoBehaviour
{
    const float SendEvery = 0.05f, Sees = 9f, Panics = 6f;

    RemotePlayer player;
    NavMeshAgent walker;
    Transform[] places;
    Transform monster;
    float nextPose, nextChoice, backAt;
    float bittenUntil;
    int missing;
    byte jacket;
    Quaternion facing = Quaternion.identity;

    public bool Down => backAt > 0f;

    public static Bot Add(RemotePlayer body, Transform[] places, Transform monster, int number)
    {
        Bot bot = body.gameObject.AddComponent<Bot>();
        bot.player = body;
        bot.places = places;
        bot.monster = monster;
        bot.jacket = (byte)(number % PlayerProgress.Jacket.Looks.Length);
        bot.walker = new GameObject("Bot Walker").AddComponent<NavMeshAgent>();
        bot.walker.radius = 0.3f;
        bot.walker.height = 1.7f;
        bot.walker.angularSpeed = 500f;
        bot.walker.acceleration = 14f;
        bot.walker.Warp(bot.Pick().position);
        bot.Pose();
        return bot;
    }

    void OnDestroy()
    {
        if (walker != null) Destroy(walker.gameObject);
    }

    /// <summary>One of the places furthest from the monster.</summary>
    Transform Pick() => places.OrderByDescending(p => Vector3.Distance(p.position, monster.position)).ElementAt(Random.Range(0, places.Length / 2));

    public void Lose(int limb)
    {
        missing |= limb;
        if ((limb & RemotePlayer.HeadBit) != 0) backAt = float.PositiveInfinity; // out until the next round
        else nextChoice = 0f; // run!
    }

    public void Bitten() => bittenUntil = Time.time + MonsterMode.BiteSeconds;

    void Update()
    {
        if (Down)
        {
            walker.isStopped = true;
        }
        else if (!walker.isOnNavMesh) walker.Warp(Pick().position);
        else
        {
            // Nobody runs from someone who looks like a person.
            float distance = CoopLevel.Current.Monster.Disguised ? 99f : Vector3.Distance(walker.transform.position, monster.position);
            bool scared = distance < Sees;
            walker.isStopped = player.IsHeld;
            walker.speed = (scared ? 2.7f : 1.2f) * (Time.time < bittenUntil ? 0.4f : 1f);
            if (Time.time > nextChoice || !walker.pathPending && walker.remainingDistance < 0.7f)
            {
                nextChoice = Time.time + (scared ? 3f : 12f);
                walker.SetDestination((scared ? Pick() : places[Random.Range(0, places.Length)]).position);
            }
        }
        if (Time.time < nextPose) return;
        nextPose = Time.time + SendEvery;
        Pose();
    }

    void Pose()
    {
        Vector3 feet = walker.transform.position;
        feet.y = 0f;
        Vector3 going = walker.velocity;
        going.y = 0f;
        if (going.magnitude > 0.2f) facing = Quaternion.Slerp(facing, Quaternion.LookRotation(going), 0.3f);
        bool panic = !Down && !CoopLevel.Current.Monster.Disguised && Vector3.Distance(feet, monster.position) < Panics;
        float step = Time.time * (panic ? 13f : 6f), swing = Mathf.Clamp01(going.magnitude) * Mathf.Sin(step);
        Vector3 Hand(float side) => feet + facing * (panic
            ? new Vector3(0.3f * side, 1.65f + 0.12f * Mathf.Sin(step + side), 0.22f) // waving them about
            : new Vector3(0.27f * side, 0.92f, 0.1f + 0.22f * swing * side));
        Quaternion hands = facing * Quaternion.Euler(panic ? -60f : 60f, 0f, 0f);
        player.Follow(new PlayerPose
        {
            Floor = 0f, Head = feet + Vector3.up * (1.66f + 0.02f * Mathf.Abs(swing)), HeadTurn = facing,
            Left = Hand(-1f), LeftTurn = hands, Right = Hand(1f), RightTurn = hands,
            FistClosed = panic, Down = Down, Missing = (byte)missing, Jacket = jacket,
        });
    }
}
