using UnityEngine;
using UnityEngine.AI;

// Biscuit, the cafe's second member of staff (user, 2026-12-04: "like Mochi, but a smarter waiter who saves food about
// to burn, for later levels"): a small dog who watches the pan, the oven, the griddle and the fryer, and when something
// done on them is close to burning, runs over, takes it off the heat and puts it on the warming cart (WarmSlot), where
// it stays hot (it steams) and never burns, until the chef takes it. Bought from the shop (level 6); built like Mochi,
// standing on two feet, one hopping mesh, no rig (CafeGrowthBuilder.BuildRescuer). He never serves and never touches plates: that is Mochi's.
[RequireComponent(typeof(NavMeshAgent))]
public class Rescuer : MonoBehaviour
{
    [SerializeField] private Transform body;    // hopped up and down
    [SerializeField] private Transform tail;    // wags about its root
    [SerializeField] private Transform hold;    // where what he rescues rides (in his paws, held out like Mochi's tray)
    [SerializeField] private Transform earLeft, earRight;   // floppy, turning about where they join his head
    [SerializeField] private Vector3 homePoint; // world position of his spot by the cart, written by the builder

    private const float Speed = 4.4f;            // quicker than Mochi (3.8): he is racing the stove
    private const float Acceleration = 30f;
    private const float Reach = 1.6f, FarthestReach = 2.6f;
    private const float Risky = 0.55f;           // how far towards burning (0 done, 1 burnt) before he goes for it
    private const float LookFor = 0.25f, GiveUpAfter = 10f;
    private const float HopRate = 2.8f, HopHeight = 0.14f, WagRate = 9f, WagDegrees = 26f;

    private NavMeshAgent agent;
    private Vector3 home;
    private CookingBase from;
    private EdibleBase carrying;
    private Vector3 carriedScale;
    private WarmSlot to;
    private float nextLook, errandSince, closeSince = -1f, hopPhase, cheerAt = -10f;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = Speed;
        agent.acceleration = Acceleration;
        agent.angularSpeed = 900f;
        agent.stoppingDistance = 0.15f;
        agent.avoidancePriority = 98;   // steps aside for everyone but Mochi
        home = homePoint != Vector3.zero ? homePoint : transform.position;
    }

    private void OnDisable()
    {
        if (carrying != null) PutDown(null);
        from = null;
        StopAllCoroutines();
        eating = false;
    }

    private void Update()
    {
        Hop(Time.deltaTime);
        if (!EnsureOnMesh() || Tutorial.Running || eating) return;

        if (carrying != null)
        {
            // Taken from his paws (the chef tapped it on the way): nothing left to do.
            if (carrying.transform.parent != hold || !carrying.gameObject.activeInHierarchy) { carrying = null; GoHome(); return; }
            if (carrying.Preparation == Prep.Burnt) { Burnt(); return; }
            if (to == null || to.IsHaveFood()) to = WarmSlot.Free(transform.position);
            if (to == null) return;   // the plate is taken: he waits with it until it is free
            if (Time.time - errandSince > GiveUpAfter) { PutDown(null); GoHome(); return; }
            if (Arrived(to.transform.position)) { PutDown(to); cheerAt = Time.time; GoHome(); }
            return;
        }

        if (from != null)
        {
            // The chef took it meanwhile (or, if he came to save it, it burnt): back home.
            var food = from.Food;
            if (food == null || food.untouchable || food.Preparation == Prep.Raw || !forBurnt && food.Preparation == Prep.Burnt
                || Time.time - errandSince > GiveUpAfter)
            { GoHome(); return; }
            if (Arrived(from.transform.position)) TakeOff();
            return;
        }

        StepAside();
        if (Time.time < nextLook) return;
        nextLook = Time.time + LookFor;
        CookingBase worst = null, burnt = null;
        bool room = WarmSlot.Free(transform.position) != null;
        foreach (var station in FindObjectsByType<CookingBase>(FindObjectsSortMode.None))
        {
            var food = station.Food;
            if (food == null || food.untouchable) continue;
            if (room && station.BurnLevel >= Risky && (worst == null || station.BurnLevel > worst.BurnLevel)) worst = station;
            if (food.Preparation == Prep.Burnt && WantsBurnt(food, room)) burnt = station;
        }
        // Saving food comes first; burnt things he only takes when the plate is taken, or now and then.
        var go = worst != null ? worst : burnt;
        if (go == null) return;
        from = go;
        forBurnt = go == burnt && worst == null;
        errandSince = Time.time;
        GoTo(go.transform.position, false);
    }

    // Burnt food left on a station (user, 2026-12-04: "when there is no room on the plate, or sometimes, he takes food
    // that has already burnt: eats it, bins it, or throws it at a customer who throws tomatoes at the chef"): always when
    // the plate is taken, otherwise half the time - decided once for each burnt thing, so he doesn't dither over it.
    private readonly System.Collections.Generic.Dictionary<EdibleBase, bool> burntCalls = new();
    private bool WantsBurnt(EdibleBase food, bool room)
    {
        if (!room) return true;
        if (burntCalls.Count > 30) burntCalls.Clear();
        if (!burntCalls.TryGetValue(food, out bool take)) burntCalls[food] = take = Random.value < 0.5f;
        return take;
    }

    // What becomes of a burnt thing in his paws: at a customer who is throwing (or about to throw) at the chef, if there
    // is one; otherwise he eats it, or takes it to the bin.
    private bool binning;
    private void Burnt()
    {
        var food = carrying;
        var target = AngryCustomer();
        if (target != null && FoodFight.Instance != null)
        {
            Face(target.transform.position);
            PutDown(null);
            burntCalls.Remove(food);
            FoodFight.Instance.PupThrows(food, hold.position, target);
            cheerAt = Time.time;
            GoHome();
            return;
        }
        var bin = FindFirstObjectByType<Bin>();
        if (!binning)
        {
            if (bin == null || Random.value < 0.5f) { StartCoroutine(Eat(food)); return; }
            binning = true;
            GoTo(bin.Mouth, false);
            return;
        }
        if (bin == null || Time.time - errandSince > GiveUpAfter) { binning = false; StartCoroutine(Eat(food)); return; }
        if (!Arrived(bin.Mouth)) return;
        binning = false;
        Face(bin.Mouth);
        PutDown(null);
        burntCalls.Remove(food);
        bin.Junk(food);
        GameSfx.Play(GameSfx.Cue.ChefThrow);
        cheerAt = Time.time;
        GoHome();
    }

    // A customer throwing at the chef right now (FoodFight.Thrower), or one of those who throw who is about to run out
    // of patience (they throw a tomato on the way out).
    private static NpcFsm AngryCustomer()
    {
        if (FoodFight.Thrower != null && FoodFight.Thrower.isActiveAndEnabled) return FoodFight.Thrower;
        NpcFsm angriest = null;
        float most = 0.8f;
        foreach (var npc in NpcFsm.Active)
        {
            if (npc == null || !npc.isActiveAndEnabled || npc.executingNpcState != ExecutingNpcState.WAIT || !Customers.ThrowsBack(npc.Kind)) continue;
            float waited = npc.WaitedSeconds / Mathf.Max(1f, npc.Patience);
            if (waited > most) { most = waited; angriest = npc; }
        }
        return angriest;
    }

    // "Nom!": into his mouth, shrinking as it goes (like Mochi with what he digs out of the bin), and back to its pool.
    private bool eating;
    private System.Collections.IEnumerator Eat(EdibleBase food)
    {
        eating = true;
        agent.ResetPath();
        var body = food.transform;
        var size = body.localScale;
        var from = body.position;
        var col = food.GetComponent<Collider>();
        if (col != null) col.enabled = false;   // not taken out of his mouth half eaten
        UICheerPop.OnSay.Invoke(transform.position + Vector3.up * 1.9f, "Nom!");
        GameSfx.Play(GameSfx.Cue.Pickup);
        var mouth = transform.position + Vector3.up * 1.25f + transform.forward * 0.35f;
        for (float t = 0f; t < 1f;)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.45f);
            if (body == null || body.parent != hold) break;
            body.position = Vector3.Lerp(from, mouth, t);
            body.localScale = size * (1f - t);
            yield return null;
        }
        if (carrying == food && body != null && body.parent == hold)
        {
            carrying = null;
            body.SetParent(null, true);
            body.localScale = carriedScale;
            burntCalls.Remove(food);
            if (col != null) col.enabled = true;
            food.gameObject.SetActive(false);   // back to its pool
        }
        else carrying = null;   // the chef took it from him meanwhile
        cheerAt = Time.time;
        yield return new WaitForSeconds(0.4f);
        eating = false;
        GoHome();
    }

    private void Face(Vector3 at)
    {
        var toward = at - transform.position;
        toward.y = 0f;
        if (toward.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toward);
    }

    private bool forBurnt;

    // Out of the way when idle (user, 2026-12-20: "the cat can't get past because of the dog"): standing still, an agent
    // is a wall to the others' avoidance, and his spot by the table is on Mochi's way. If Mochi or the chef comes walking
    // at him, he hops a step aside across their way; once nobody has come by for a while he goes back to his spot.
    private Waiter mochi;
    private PlayerFSM chef;
    private float nextAside, lastPassed = -10f;
    private void StepAside()
    {
        if (Time.time < nextAside) return;
        nextAside = Time.time + 0.2f;
        if (mochi == null) mochi = FindFirstObjectByType<Waiter>();
        if (chef == null) chef = FindFirstObjectByType<PlayerFSM>();
        foreach (var mover in new Component[] { mochi, chef })
        {
            if (mover == null || !mover.gameObject.activeInHierarchy) continue;
            var theirs = mover.GetComponent<NavMeshAgent>();
            if (theirs == null || !theirs.isOnNavMesh || theirs.velocity.sqrMagnitude < 0.1f) continue;
            var toMe = transform.position - mover.transform.position;
            toMe.y = 0f;
            var way = theirs.velocity;
            way.y = 0f;
            if (toMe.magnitude > 1.8f || Vector3.Dot(toMe, way) < 0f) continue;   // near, and ahead of them
            lastPassed = Time.time;
            if (agent.hasPath && agent.remainingDistance > 0.3f) return;          // already stepping
            var side = Vector3.Cross(Vector3.up, way.normalized);
            if (Vector3.Dot(toMe, side) < 0f) side = -side;
            GoTo(transform.position + side * 1.4f - way.normalized * 0.3f, true);
            return;
        }
        // Nobody about for a few seconds, and away from his spot: back to it.
        var fromHome = transform.position - home;
        fromHome.y = 0f;
        if (Time.time - lastPassed > 4f && fromHome.sqrMagnitude > 0.5f * 0.5f && !agent.hasPath) GoTo(home, true);
    }

    private void TakeOff()
    {
        var food = from.Food;
        food.RemoveFromList();
        carriedScale = food.transform.localScale;
        // Keeping its world size under his scaled body (food never changes size: user, 2026-12-04 - it was set again on
        // top of this and came out 2.4 times too big).
        food.transform.SetParent(hold, true);
        food.transform.localPosition = Vector3.zero;
        carrying = food;
        from = null;
        errandSince = Time.time;
        if (food.Preparation == Prep.Burnt) return;   // (Burnt decides where it goes)
        to = WarmSlot.Free(transform.position);
        KitchenFx.Hearts(hold.position + Vector3.up * 0.3f, 2);
        if (to != null) GoTo(to.transform.position, false);
    }

    // Onto the warm plate - or, with nowhere to put it (null), simply out of his paws, as it was.
    private void PutDown(WarmSlot slot)
    {
        var food = carrying;
        carrying = null;
        food.transform.SetParent(null, true);
        food.transform.localScale = carriedScale;
        if (slot != null) slot.UseFood(food);
    }

    private void GoHome()
    {
        from = null;
        to = null;
        binning = false;
        GoTo(home, true);
    }

    private void GoTo(Vector3 target, bool brake)
    {
        if (!agent.isOnNavMesh) return;
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        agent.autoBraking = brake;
        agent.SetDestination(NavMesh.SamplePosition(target, out var floor, 4f, filter) ? floor.position : target);
    }

    // As Mochi: near enough, or as near as the floor lets him for a moment (Waiter.Arrived).
    private bool Arrived(Vector3 at)
    {
        if (!agent.isOnNavMesh || agent.pathPending) return false;
        float flat = new Vector2(at.x - transform.position.x, at.z - transform.position.z).magnitude;
        if (flat <= Reach) return true;
        if (flat <= FarthestReach && agent.remainingDistance <= 0.9f)
        {
            if (closeSince < 0f) closeSince = Time.time;
            if (Time.time - closeSince >= 0.4f) { closeSince = -1f; return true; }
        }
        else closeSince = -1f;
        if (!agent.hasPath && agent.remainingDistance <= 0.1f) GoTo(at, false);   // nudged off his way: ask again
        return false;
    }

    // Revealed by the shop, he is switched on at his corner before his group is full size (see Waiter.EnsureOnMesh).
    private bool EnsureOnMesh()
    {
        if (agent.isOnNavMesh) return true;
        if (transform.parent != null && transform.parent.lossyScale.x < 0.95f) return false;
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        if (!NavMesh.SamplePosition(home, out var floor, 6f, filter)) return false;
        if (!agent.Warp(floor.position)) { agent.enabled = false; agent.enabled = true; agent.Warp(floor.position); }
        return agent.isOnNavMesh;
    }

    // A hop like Mochi's, a little quicker, and a tail that never stops wagging.
    private void Hop(float dt)
    {
        if (body == null) return;
        float speed = agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
        bool moving = speed > 0.3f;
        if (moving || hopPhase > 0f) hopPhase += dt * HopRate * (moving ? Mathf.Clamp(speed / Speed, 0.6f, 1.15f) : 1f);
        if (hopPhase >= 1f) hopPhase = moving ? hopPhase % 1f : 0f;
        float u = hopPhase, air = 4f * u * (1f - u);
        float landing = Mathf.Max(0f, 1f - Mathf.Min(u, 1f - u) / 0.18f) * (moving ? 1f : 0f);
        float cheer = (Time.time - cheerAt) / 0.5f;
        float lift = air * HopHeight + (cheer >= 0f && cheer < 1f ? 0.18f * 4f * cheer * (1f - cheer) : 0f);
        standing = Mathf.MoveTowards(standing, moving || hopPhase > 0f ? 0f : 1f, dt * 3f);
        var (idleLift, idlePitch, idleYaw, idleRoll, idleBreath, wagBoost) = Idle(dt);
        lift += idleLift * standing;
        float tall = 1f + air * 0.08f - landing * 0.14f + idleBreath * standing, wide = 1f / Mathf.Sqrt(tall);
        body.localPosition = new Vector3(0f, lift, 0f);
        body.localRotation = Quaternion.Euler(Mathf.Clamp01(speed / Speed) * 7f + idlePitch * standing, idleYaw * standing, idleRoll * standing);
        body.localScale = new Vector3(wide, tall, wide);
        if (hold != null) hold.localPosition = new Vector3(hold.localPosition.x, HoldHeight + lift, hold.localPosition.z);
        // Standing, the tail wags in bursts (swelling and resting) and goes like mad when he is pleased; on the move, steady.
        float burst = 0.45f + 0.55f * Mathf.Max(0f, Mathf.Sin(Time.time * 0.8f));
        float wag = WagDegrees * Mathf.Lerp(1f, burst, standing) * wagBoost;
        if (tail != null) tail.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * WagRate * (wagBoost > 1f ? 1.6f : 1f)) * wag, 0f);
        Ears(air, moving, dt);
    }

    // Standing about he is never still (user, 2026-12-20: "the dog has no idle animation, he looks lifeless"): he breathes
    // and sways a little all the time, and every few seconds does one of his little things - sniffs the air (quick nods),
    // gives a happy double bounce, looks round one way and the other, or tilts his head like a puzzled pup.
    private float standing, nextAct, actStart = -10f;
    private int act = -1;
    private const float ActSeconds = 1.4f;

    private (float lift, float pitch, float yaw, float roll, float breath, float wag) Idle(float dt)
    {
        float t = Time.time;
        float breath = 0.022f * Mathf.Sin(t * 2.3f);
        float roll = 3.5f * Mathf.Sin(t * 1.25f);
        if (standing < 0.99f) { nextAct = Mathf.Max(nextAct, t + 1.5f); return (0f, 0f, 0f, roll, breath, 1f); }
        if (act < 0 && t >= nextAct) { act = Random.Range(0, 4); actStart = t; }
        if (act < 0) return (0f, 0f, 0f, roll, breath, 1f);
        float k = (t - actStart) / ActSeconds;
        if (k >= 1f) { act = -1; nextAct = t + Random.Range(2.5f, 5.5f); return (0f, 0f, 0f, roll, breath, 1f); }
        float env = Mathf.Sin(k * Mathf.PI);   // in and out
        switch (act)
        {
            case 0:   // sniff: three quick nods, nose up
                return (0f, -6f * env + 7f * Mathf.Sin(k * Mathf.PI * 6f) * env, 0f, roll * 0.4f, breath, 1f);
            case 1:   // happy bounce: two little hops, tail going
            {
                float hop = Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2f));
                return (0.07f * hop, 0f, 0f, roll, breath + 0.04f * hop, 1.6f);
            }
            case 2:   // look round: one way, then the other, then back
                return (0f, 0f, 30f * Mathf.Sin(k * Mathf.PI * 2f), roll * 0.5f, breath, 1f);
            default:  // head tilt: "hm?"
                return (0f, 0f, 0f, roll + 14f * env, breath, 0.6f);
        }
    }

    // The ears lag behind the hop (user, 2026-12-04: "his ears should flap sweetly as he moves"): up as he lands, down as
    // he rises, a little out to the sides; standing, they sway slowly. A spring, so they overshoot and settle.
    private float earAngle, earVelocity, nextFlick;
    private void Ears(float air, bool moving, float dt)
    {
        if (earLeft == null || earRight == null) return;
        // Standing: a slow sway, and now and then a flick (a quick twitch the spring then settles).
        float want = moving ? 38f * (0.5f - air) : 5f * Mathf.Sin(Time.time * 1.8f);
        if (!moving && Time.time >= nextFlick) { earVelocity += Random.Range(-1f, 1f) > 0f ? 260f : -260f; nextFlick = Time.time + Random.Range(2f, 4.5f); }
        earVelocity += ((want - earAngle) * 160f - earVelocity * 9f) * dt;
        earAngle += earVelocity * dt;
        earLeft.localRotation = Quaternion.Euler(0f, 0f, -earAngle - 6f);
        earRight.localRotation = Quaternion.Euler(0f, 0f, earAngle + 6f);
    }

    private const float HoldHeight = 0.36f;   // at his paws (CafeGrowthBuilder.DogPaws)
}
