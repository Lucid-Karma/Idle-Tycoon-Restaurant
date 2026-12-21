using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerAnimationController : MonoBehaviour
{
    private Animator animator;
    public Animator Animator { get { return (animator == null) ? animator = GetComponent<Animator>() : animator; } }

    PlayerFSM playerFsm;
    PlayerFSM PlayerFSM { get { return (playerFsm == null) ? playerFsm = GetComponentInParent<PlayerFSM>() : playerFsm; } }

    private void OnEnable()
    {
        PlayerFSM.OnPlayerIdle.AddListener(() => InvokeTrigger("Idle"));
        PlayerFSM.OnPlayerRun.AddListener(() => InvokeTrigger("Run"));
        PlayerFSM.OnPlayerInteract.AddListener(() => InvokeTrigger("Interact"));
        PlayerFSM.OnPlayerSlip.AddListener(OnSlip);
    }

    private void OnSlip() => InvokeTrigger(PlayerFSM.SlipsForward ? "SlipForward" : "Slip");

    private void OnDisable()
    {
        PlayerFSM.OnPlayerIdle.RemoveListener(() => InvokeTrigger("Idle"));
        PlayerFSM.OnPlayerRun.RemoveListener(() => InvokeTrigger("Run"));
        PlayerFSM.OnPlayerInteract.RemoveListener(() => InvokeTrigger("Interact"));
        PlayerFSM.OnPlayerSlip.RemoveListener(OnSlip);
    }

    // The run cycle (Running_B) carries him 2.2 m/s, measured over its feet's ground contacts (Editor/StrideMeter). It plays
    // exactly as fast as he moves - faster at a full run (4.6 m/s, more with the coffee), slower as he speeds up and
    // slows down - so a foot on the floor stays where it is put (user, 2026-11-07: "they slide as if ice skating";
    // it was held between 1x and 1.45x, and slid). Everything else plays at normal speed. Checked in play frame by frame
    // (StrideMeter.Probe, 2026-11-07): strides 1.95-2.19 swept, the planted foot's slide crosses zero at 2.19.
    private const float RunStride = 2.19f;

    private void Update()
    {
        var fsm = PlayerFSM;
        float pace = fsm.executingState == ExecutingState.RUN ? fsm.Agent.velocity.magnitude / RunStride : 1f;
        Animator.speed = fsm.executingState == ExecutingState.RUN ? Mathf.Clamp(pace, 0.35f, 3f) : 1f;
        StopRunningOnTheSpot(fsm);
        Footsteps(fsm);
    }

    // A step sounds as a foot comes down (GameSfx.Step): its height in the model drops back near the lowest it gets in
    // the run, after it was lifted. Read off the feet, so it stays on the beat at any pace.
    private Transform[] feet;
    private readonly float[] footLow = { float.MaxValue, float.MaxValue }, footHigh = { float.MinValue, float.MinValue };
    private readonly bool[] footLifted = new bool[2];
    private bool wasRunning;

    private void Footsteps(PlayerFSM fsm)
    {
        if (feet == null)
        {
            feet = new Transform[2];
            foreach (var t in GetComponentsInChildren<Transform>())
                if (t.name == "foot.l") feet[0] = t; else if (t.name == "foot.r") feet[1] = t;
        }
        bool running = fsm.executingState == ExecutingState.RUN && !fsm.IsStunned && fsm.Agent.velocity.sqrMagnitude > 0.25f
                       && Animator.GetCurrentAnimatorStateInfo(0).IsName("Run");
        // Stopping with a foot in the air: it comes down as he stands, so it gets its step too (user, 2026-12-04: "the
        // last step of the walk makes no sound" - the run ended before that foot landed). Not when he trips (stunned).
        if (wasRunning && !running && !fsm.IsStunned)
            for (int i = 0; i < 2; i++)
                if (footLifted[i] && feet[i] != null) { GameSfx.Step(feet[i].position); break; }
        wasRunning = running;
        for (int i = 0; i < 2; i++)
        {
            if (feet[i] == null) continue;
            float y = transform.InverseTransformPoint(feet[i].position).y;
            if (!running) { footLifted[i] = false; continue; }
            footLow[i] = Mathf.Min(footLow[i], y);
            footHigh[i] = Mathf.Max(footHigh[i], y);
            float lift = footHigh[i] - footLow[i];
            if (lift < 1e-3f) continue;
            if (y > footLow[i] + 0.5f * lift) footLifted[i] = true;
            else if (footLifted[i] && y < footLow[i] + 0.2f * lift)
            {
                footLifted[i] = false;
                GameSfx.Step(feet[i].position);
            }
        }
    }

    // The legs follow what he does, not only the triggers (user, 2026-11-09: "waiting for the patty to cook, he stays in
    // the run animation"): a "Run" trigger left over from a frame that also sent "Idle" fired after it, and nothing sent
    // "Idle" again while he stood at the pan. Running on the spot for a moment longer than a path takes to start: stand.
    private float stillSince = -1f;

    private void StopRunningOnTheSpot(PlayerFSM fsm)
    {
        bool moving = fsm.executingState == ExecutingState.RUN && fsm.Agent.velocity.sqrMagnitude > 0.04f;
        bool runAnim = Animator.GetCurrentAnimatorStateInfo(0).IsName("Run") && !Animator.IsInTransition(0);
        if (moving || !runAnim || fsm.IsStunned) { stillSince = -1f; return; }
        if (stillSince < 0f) stillSince = Time.time;
        else if (Time.time - stillSince > 0.25f)
        {
            Animator.ResetTrigger("Run");
            Animator.SetTrigger("Idle");
            stillSince = -1f;
        }
    }

    private void InvokeTrigger(string value)
    {
        // Only the latest wish counts: an older one still pending would otherwise fire a frame after it.
        if (value != "Run") Animator.ResetTrigger("Run");
        if (value != "Idle") Animator.ResetTrigger("Idle");
        Animator.SetTrigger(value);
    }

    #region EventBasedMethods
    public void StopPlayerInteraction()
    {
        PlayerFSM.executingState = ExecutingState.IDLE;
    }
    #endregion
}