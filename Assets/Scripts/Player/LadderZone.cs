using System.Collections.Generic;
using UnityEngine;

/// <summary>Trigger volume in front of a ladder. The player's PlayerLadder reads the ladder data from here.</summary>
[RequireComponent(typeof(BoxCollider))]
public class LadderZone : MonoBehaviour
{
    public Vector3 ladderCenter;               // world position of the ladder (xz used)
    public Vector3 outward = Vector3.forward;  // horizontal direction pointing away from the wall (the side you climb from)
    public float baseY = 0f;                   // ground level
    public float topY = 3.5f;                  // roof level
    public float halfDepth = 0.2f;             // half thickness of the ladder
    public bool isTop;                         // true = zone on the roof edge, used to climb DOWN

    static readonly List<LadderZone> all = new List<LadderZone>();
    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }

    /// <summary>The ladder whose centre line is closest (on the ground plane) to a world position.</summary>
    public static LadderZone Nearest(Vector3 p)
    {
        LadderZone best = null; float bd = float.MaxValue;
        foreach (var l in all)
        {
            float d = new Vector2(l.ladderCenter.x - p.x, l.ladderCenter.z - p.z).sqrMagnitude;
            if (d < bd) { bd = d; best = l; }
        }
        return best;
    }

    void OnTriggerStay(Collider other)
    {
        var p = other.GetComponentInParent<PlayerLadder>();
        if (p != null) p.Offer(this);
    }

    void OnTriggerExit(Collider other)
    {
        var p = other.GetComponentInParent<PlayerLadder>();
        if (p != null) p.Withdraw(this);
    }
}
