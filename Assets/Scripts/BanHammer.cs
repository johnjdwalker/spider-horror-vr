using UnityEngine;

/// <summary>Sends away whatever its head hits, held or thrown: a monster for a while, a friend out of the lobby for good.</summary>
public class BanHammer : OwnerHammer
{
    [SerializeField] float touchDistance = 0.7f;
    [SerializeField] float secondsBanned = 45f;
    [SerializeField] float headRadius = 0.08f;

    protected override void Update()
    {
        base.Update();
        if (!Taken) return;
        foreach (RemotePlayer player in Coop.Others)
        {
            if (!player.IsHit(head.position, headRadius)) continue;
            AudioSource.PlayClipAtPoint(ProceduralSounds.Clunk(), head.position);
            Coop.BanPlayer(player);
            return;
        }

        foreach (IMonster monster in Monsters)
        {
            if (monster.IsBanned || monster.IsGone || monster is Ghost { IsHere: false } or Mannequin { IsHere: false }) continue;
            if (Vector3.Distance(head.position, monster.Middle) > touchDistance * monster.Size) continue;
            AudioSource.PlayClipAtPoint(ProceduralSounds.Clunk(), head.position);
            monster.Ban(secondsBanned);
            game.MonsterBanned();
        }
    }
}
