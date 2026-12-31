using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Everything the others need to draw a player, sent 20 times a second.</summary>
public class PlayerPose
{
    public struct Held
    {
        public byte Thing;
        public Vector3 At;
        public Quaternion Turn;
    }

    public float Floor;
    public Vector3 Head, Left, Right;
    public Quaternion HeadTurn, LeftTurn, RightTurn;
    public bool LightOn, FistClosed, Unseen, Owner, Down;
    public bool Legless, Monster, LeftGrip, RightGrip;
    /// <summary>Bare: pulls themselves apart, so the right hand is free and has no flashlight.</summary>
    public bool Bare, Sawing;
    public byte Beam, Gloves, Jacket, Hat, Watch, Gun, Skin, Hoodie, Pants, Shoes;
    /// <summary>How loud they are, for a monster that listens: 0 to 100.</summary>
    public byte Noise;
    /// <summary>The player they look like, plus one, while they are the mimic. 0 when they look like themselves.</summary>
    public ushort Copies;
    /// <summary>Which monster they are, from MonsterMode.Kinds.</summary>
    public byte Kind;
    /// <summary>How far each arm has grown back after they pulled it off: a stage of PlayerBody, the left one in the low four bits.</summary>
    public byte Limbs;
    /// <summary>The same for single fingers: three bits each, the left hand first.</summary>
    public uint Fingers;
    /// <summary>What holds the revolver in Russian roulette: 0 nothing, 1 the left hand, 2 the right one.</summary>
    public byte GunHand;
    /// <summary>The bits of RemotePlayer for what is off, and whether they took their head off themselves.</summary>
    public byte Missing;
    /// <summary>For the imposter only, never sent: 0 to 3, how far it has stopped being like a person.</summary>
    public int Creep;
    /// <summary>The look of their pet, 0 for none, with what it does and where it is.</summary>
    public byte Pet;
    public ushort PetDoes;
    public Vector3 PetAt;
    public float PetYaw;
    /// <summary>They sit in a kart. The head and the hands are then measured from the kart.</summary>
    public bool Riding;
    public Vector2 KartAt;
    public float KartYaw, KartSpeed, KartWheel, KartTotal;
    /// <summary>For the leaderboard: what they earned in this server, and their level.</summary>
    public int Score;
    public ushort Level;
    public readonly List<Held> Things = new List<Held>();

    /// <summary>Takes over the clothes and the colours of someone else.</summary>
    public void DressAs(PlayerPose other)
    {
        Beam = other.Beam; Gloves = other.Gloves; Jacket = other.Jacket; Hat = other.Hat; Watch = other.Watch;
        Hoodie = other.Hoodie; Pants = other.Pants; Shoes = other.Shoes;
    }

    public void Write(BinaryWriter w)
    {
        w.Write((byte)((LightOn ? 1 : 0) | (FistClosed ? 2 : 0) | (Unseen ? 4 : 0) | (Owner ? 8 : 0) | (Down ? 16 : 0) | (Riding ? 32 : 0)));
        w.Write((byte)((Legless ? 1 : 0) | (Monster ? 2 : 0) | (LeftGrip ? 4 : 0) | (RightGrip ? 8 : 0) | (Bare ? 16 : 0) | (Sawing ? 32 : 0) | GunHand << 6));
        w.Write(Missing);
        w.Write(Beam); w.Write(Gloves); w.Write(Jacket);
        w.Write(Hat); w.Write(Watch); w.Write(Gun); w.Write(Skin);
        w.Write(Hoodie); w.Write(Pants); w.Write(Shoes); w.Write(Kind); w.Write(Limbs); w.Write(Fingers); w.Write(Noise); w.Write(Copies);
        w.Write(Pet);
        if (Pet > 0) { w.Write(PetDoes); Put(w, PetAt); w.Write(PetYaw); }
        w.Write(Score); w.Write(Level);
        if (Riding) { w.Write(KartAt.x); w.Write(KartAt.y); w.Write(KartYaw); w.Write(KartSpeed); w.Write(KartWheel); w.Write(KartTotal); }
        w.Write(Floor);
        Put(w, Head); Put(w, HeadTurn);
        Put(w, Left); Put(w, LeftTurn);
        Put(w, Right); Put(w, RightTurn);
        w.Write((byte)Things.Count);
        foreach (Held held in Things) { w.Write(held.Thing); Put(w, held.At); Put(w, held.Turn); }
    }

    public static PlayerPose Read(BinaryReader r)
    {
        byte flags = r.ReadByte(), more = r.ReadByte();
        var pose = new PlayerPose
        {
            LightOn = (flags & 1) != 0, FistClosed = (flags & 2) != 0, Unseen = (flags & 4) != 0, Owner = (flags & 8) != 0, Down = (flags & 16) != 0, Riding = (flags & 32) != 0,
            Legless = (more & 1) != 0, Monster = (more & 2) != 0, LeftGrip = (more & 4) != 0, RightGrip = (more & 8) != 0, Bare = (more & 16) != 0, Sawing = (more & 32) != 0, GunHand = (byte)(more >> 6), Missing = r.ReadByte(),
            Beam = r.ReadByte(), Gloves = r.ReadByte(), Jacket = r.ReadByte(),
            Hat = r.ReadByte(), Watch = r.ReadByte(), Gun = r.ReadByte(), Skin = r.ReadByte(),
            Hoodie = r.ReadByte(), Pants = r.ReadByte(), Shoes = r.ReadByte(), Kind = r.ReadByte(), Limbs = r.ReadByte(), Fingers = r.ReadUInt32(), Noise = r.ReadByte(), Copies = r.ReadUInt16(),
            Pet = r.ReadByte(),
        };
        if (pose.Pet > 0)
        {
            pose.PetDoes = r.ReadUInt16();
            pose.PetAt = Vector(r);
            pose.PetYaw = r.ReadSingle();
        }
        pose.Score = r.ReadInt32();
        pose.Level = r.ReadUInt16();
        if (pose.Riding)
        {
            pose.KartAt = new Vector2(r.ReadSingle(), r.ReadSingle());
            pose.KartYaw = r.ReadSingle();
            pose.KartSpeed = r.ReadSingle();
            pose.KartWheel = r.ReadSingle();
            pose.KartTotal = r.ReadSingle();
        }
        pose.Floor = r.ReadSingle();
        pose.Head = Vector(r); pose.HeadTurn = Turn(r);
        pose.Left = Vector(r); pose.LeftTurn = Turn(r);
        pose.Right = Vector(r); pose.RightTurn = Turn(r);
        int count = r.ReadByte();
        for (int i = 0; i < count; i++) pose.Things.Add(new Held { Thing = r.ReadByte(), At = Vector(r), Turn = Turn(r) });
        return pose;
    }

    public static void Put(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
    public static Vector3 Vector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    static void Put(BinaryWriter w, Quaternion q) { w.Write(Small(q.x)); w.Write(Small(q.y)); w.Write(Small(q.z)); w.Write(Small(q.w)); }
    static Quaternion Turn(BinaryReader r)
    {
        var q = new Quaternion(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
        return q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f ? Quaternion.identity : q.normalized;
    }
    static short Small(float part) => (short)Mathf.RoundToInt(Mathf.Clamp(part, -1f, 1f) * 32000f);
}
