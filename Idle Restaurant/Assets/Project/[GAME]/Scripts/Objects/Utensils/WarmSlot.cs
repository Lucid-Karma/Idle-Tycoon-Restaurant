using System.Collections.Generic;
using UnityEngine;

// A place on the warming cart (CafeGrowthBuilder.BuildRescuer): Biscuit the dog puts here what he takes off the heat
// just before it burns (Rescuer). Nothing cooks here and nothing burns; it steams (BurnSmoke) to say it is still hot.
// Only he puts things down here - the chef takes them (a tap on the food: PlayerFSM.GetFood) - and Mochi leaves it
// alone: it is not a Plate (user, 2026-12-04: "a special plate of its own, that can be told apart, since Mochi serves
// what is put on a plate").
public class WarmSlot : NonStackBase
{
    public static readonly List<WarmSlot> All = new();

    // Never a place to drop things on: its own collider stays off, the food on it is what is tapped.
    protected override void OnEnable() => All.Add(this);
    protected override void OnDisable() => All.Remove(this);
    public override void EnableCollider() { }

    public override void Start()
    {
        base.Start();
        if (placeableCollider != null) placeableCollider.enabled = false;
    }

    public override bool IsSuitable(EdibleBase ingredient) => !IsHaveFood();

    public override void UseFood(EdibleBase ingredient)
    {
        base.UseFood(ingredient);
        BurnSmoke.Steam(ingredient);
    }

    // A free place on the cart, the nearest to `from`; null when the cart is full.
    public static WarmSlot Free(Vector3 from)
    {
        WarmSlot best = null;
        float nearest = float.PositiveInfinity;
        foreach (var slot in All)
        {
            if (slot == null || slot.IsHaveFood() || !slot.isActiveAndEnabled) continue;
            float d = (slot.transform.position - from).sqrMagnitude;
            if (d < nearest) { nearest = d; best = slot; }
        }
        return best;
    }
}
