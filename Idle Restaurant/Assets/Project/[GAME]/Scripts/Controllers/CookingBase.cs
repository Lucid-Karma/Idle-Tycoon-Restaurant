using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CookingBase : NonStackBase
{
    protected enum State
    {
        Idle,
        Cook
    }
    protected State state;
    protected float cookingTimer;
    protected float maxCookingTime;

    // How near the done food on it is to burning: 0 just done, 1 burnt; 0 while it is raw, burnt or empty (Rescuer).
    public float BurnLevel => Food != null && Food.Preparation == Prep.Good && state == State.Cook && StageLength > 0f
        ? cookingTimer / StageLength : 0f;
    protected virtual float StageLength => maxCookingTime;

    public override void Start()
    {
        base.Start();
        state = State.Idle;
    }

    public override void UseFood(EdibleBase ingredient)
    {
        base.UseFood(ingredient);
        BurnSmoke.Steam(ingredient);   // on the heat: steam while it cooks, and for a while once it is done
    }
}
