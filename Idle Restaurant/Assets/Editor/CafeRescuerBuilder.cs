using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Biscuit the dog and his warming cart (user, 2026-12-04: "like Mochi, a smarter waiter who saves food about to burn,
// for later levels"; "it puts it on a special plate of its own, that can be told apart from the others"). Built like
// Mochi out of low-poly balls (Parts, CafeStaffBuilder): a caramel pup standing on two feet like Mochi, with floppy
// ears and a tomato-red bandana, and a little table with one glowing hot plate, a size up - nothing like the island's white
// plates, so a patty on it reads as "kept warm", not "ready to serve". One shop item ("rescuer", level 6, $150).
public static partial class CafeGrowthBuilder
{
    static readonly Vector3 CartAt = new Vector3(7.2f, 1.5f, 18.0f);      // the kitchen's front edge, between the second
                                                                          // board and the kitchen line, out of the way
    static readonly Vector3 DogHome = new Vector3(8.7f, 1.5f, 18.6f);
    const float DogSize = 2.4f;                                           // Mochi's size
    static readonly Vector3 DogPaws = new Vector3(0f, 0.36f, 0.24f);      // (Rescuer.HoldHeight)
    static readonly Vector3 DogTailRoot = new Vector3(0f, 0.2f, -0.17f);
    static readonly Color Caramel = new Color(0.86f, 0.62f, 0.38f);

    [MenuItem("Tools/Chibi Cafe/9c Build the Rescue Dog")]
    public static void BuildRescuer()
    {
        var upgrades = GameObject.Find("Level").transform.Find("Upgrades");
        var group = upgrades.Find("Upgrade Rescuer");
        if (group == null)
        {
            group = new GameObject("Upgrade Rescuer").transform;
            group.SetParent(upgrades, false);
        }
        for (int i = group.childCount - 1; i >= 0; i--) Object.DestroyImmediate(group.GetChild(i).gameObject);
        group.gameObject.SetActive(true);

        BuildCart(group);
        BuildDog(group);

        group.gameObject.SetActive(false);
        AddRescuerToShop(group.gameObject);
        RenderIcons("rescuer");
        EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        Debug.Log("[CafeGrowth] built the rescue dog and his cart");
    }

    // The kitchen's own little table (the second board's, KayKit) with a hot plate on it: a KayKit plate glowing
    // tomato-orange, not the island's white ones, so food on it reads as "kept warm", not "ready to serve" (the first
    // try, a yellow cart with a heat lamp, the user did not like: "the cart isn't nice at all").
    static void BuildCart(Transform group)
    {
        var cart = new GameObject("Warming Table");
        cart.transform.SetParent(group, false);
        cart.transform.position = CartAt;

        var source = GameObject.Find("Level").transform.Find("Upgrades/Upgrade Board/kitchentable_A");
        var table = Object.Instantiate(source.gameObject, cart.transform);
        table.name = "kitchentable_A";
        table.SetActive(true);
        foreach (var obstacle in table.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) Object.DestroyImmediate(obstacle);
        foreach (var collider in table.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
        table.transform.position = CartAt;
        table.transform.rotation = source.rotation;
        float top = RendererBounds(table.transform).max.y;

        var island = Object.FindFirstObjectByType<Plate>(FindObjectsInactive.Include).GetComponentInChildren<MeshFilter>(true);
        var plateModel = AssetDatabase.LoadAssetAtPath<GameObject>(PlateModel);
        var hot = HotPlateMaterial(island != null ? island.GetComponent<MeshRenderer>().sharedMaterial : null);
        // One hot plate, a little bigger than the island's, one thing at a time (user, 2026-12-04).
        var plate = (GameObject)PrefabUtility.InstantiatePrefab(plateModel, cart.transform);
        PrefabUtility.UnpackPrefabInstance(plate, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        plate.name = "Hot Plate";
        plate.transform.position = new Vector3(CartAt.x, top, CartAt.z);
        if (island != null) plate.transform.localScale = island.transform.lossyScale * 1.25f;
        foreach (var r in plate.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = hot;
        foreach (var collider in plate.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
        float surface = RendererBounds(plate.transform).max.y;
        var slot = new GameObject("Warm Slot");
        slot.transform.SetParent(cart.transform, false);
        slot.transform.position = new Vector3(CartAt.x, surface, CartAt.z);
        Get<WarmSlot>(slot);
        // Walked round, a little tighter than its outline (the carve grows by the chef's radius).
        Carve(cart.transform, round: false, fit: 0.75f);
    }

    const string PlateModel = "Assets/Models/KayKit_Restaurant_Bits_1.0_FREE/Assets/fbx (unity)/plate.fbx";

    // The island plates' own material (texture and all), tinted tomato-orange and glowing a little: hot.
    static Material HotPlateMaterial(Material plate)
    {
        string path = MatDir + "WarmPlate.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = plate != null ? new Material(plate) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.35f));
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(0.9f, 0.32f, 0.12f) * 0.6f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Mochi's build, a pup's head: on two little feet, body and head stacked, paws held out in front to carry (what he
    // rescues rides there, Hold), floppy ears of their own that swing as he hops (Rescuer.Ears).
    static void BuildDog(Transform group)
    {
        var go = new GameObject("Rescuer");
        go.transform.SetParent(group, false);
        var body = new GameObject("Dog");
        body.transform.SetParent(go.transform, false);

        var d = new Parts();
        const int Fur = 0, Ink = 1, Light = 2;   // caramel, ink, cream
        foreach (float x in new[] { -0.10f, 0.10f })
            d.Ball(Light, new Vector3(x, 0.055f, 0.03f), new Vector3(0.075f, 0.055f, 0.095f), 8, 5);   // feet
        d.Ball(Fur, new Vector3(0f, 0.24f, 0f), new Vector3(0.20f, 0.19f, 0.18f));                    // body
        d.Ball(Light, new Vector3(0f, 0.22f, 0.1f), new Vector3(0.12f, 0.13f, 0.1f), 8, 5);            // tummy
        foreach (float x in new[] { -0.16f, 0.16f })
            d.Ball(Light, new Vector3(x, 0.33f, 0.16f), new Vector3(0.07f, 0.06f, 0.08f), 8, 5);       // paws, out in front
        d.Ball(Fur, new Vector3(0f, 0.55f, 0.01f), new Vector3(0.22f, 0.2f, 0.21f));                   // head
        d.Ball(Light, new Vector3(0f, 0.49f, 0.18f), new Vector3(0.11f, 0.08f, 0.08f), 8, 5);          // muzzle
        d.Ball(Ink, new Vector3(0f, 0.53f, 0.255f), new Vector3(0.042f, 0.032f, 0.03f), 6, 4);         // nose
        foreach (float x in new[] { -0.085f, 0.085f })
            d.Ball(Ink, new Vector3(x, 0.6f, 0.185f), new Vector3(0.033f, 0.042f, 0.03f), 8, 5);       // eyes
        d.Ball(Fur, new Vector3(0.06f, 0.72f, 0.02f), new Vector3(0.05f, 0.04f, 0.05f), 6, 4);         // a tuft
        Get<MeshFilter>(body).sharedMesh = SaveMesh(d.Build("RescuerDog"));
        var fur = FlatMaterial("RescuerFur", Caramel);
        Get<MeshRenderer>(body).sharedMaterials = new[] { fur, FlatMaterial("WaiterInk", UITokens.Colors.Ink), FlatMaterial("RescuerCream", UITokens.Colors.Cream) };

        // A tomato-red bandana at his neck: staff, like Mochi's bow.
        var bandana = new GameObject("Bandana");
        bandana.transform.SetParent(body.transform, false);
        var k = new Parts();
        k.Ball(0, new Vector3(0f, 0.38f, 0.01f), new Vector3(0.17f, 0.035f, 0.16f), 8, 4);
        k.Cone(0, new Vector3(0f, 0.39f, 0.14f), new Vector3(0f, 0.28f, 0.2f), 0.1f, 6);
        Get<MeshFilter>(bandana).sharedMesh = SaveMesh(k.Build("RescuerBandana"));
        Get<MeshRenderer>(bandana).sharedMaterial = FlatMaterial("RescuerBandana", UITokens.Colors.Tomato);

        // Floppy ears, each turning about where it joins the head.
        var ears = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            var ear = new GameObject(i == 0 ? "Ear L" : "Ear R");
            ear.transform.SetParent(body.transform, false);
            // Small, close to the head (bigger ones hanging out "looked silly": user, 2026-12-04).
            ear.transform.localPosition = new Vector3(side * 0.19f, 0.66f, 0.0f);
            var e = new Parts();
            e.Ball(0, new Vector3(side * 0.03f, -0.1f, 0f), new Vector3(0.06f, 0.13f, 0.085f), 8, 5);
            Get<MeshFilter>(ear).sharedMesh = SaveMesh(e.Build(i == 0 ? "RescuerEarL" : "RescuerEarR"));
            Get<MeshRenderer>(ear).sharedMaterial = FlatMaterial("RescuerEar", new Color(0.62f, 0.4f, 0.24f));
            ears[i] = ear.transform;
        }

        var tail = new GameObject("Tail");
        tail.transform.SetParent(body.transform, false);
        tail.transform.localPosition = DogTailRoot;
        var t = new Parts();
        for (int i = 0; i < 4; i++)
        {
            float u = i / 3f;
            var at = DogTailRoot + new Vector3(0f, u * 0.14f, -u * 0.08f);
            t.Ball(0, at - DogTailRoot, Vector3.one * Mathf.Lerp(0.05f, 0.032f, u), 7, 4);
        }
        Get<MeshFilter>(tail).sharedMesh = SaveMesh(t.Build("RescuerTail"));
        Get<MeshRenderer>(tail).sharedMaterial = fur;

        var hold = new GameObject("Hold");
        hold.transform.SetParent(go.transform, false);
        hold.transform.localPosition = DogPaws;

        var chef = Object.FindFirstObjectByType<PlayerFSM>().GetComponent<UnityEngine.AI.NavMeshAgent>();
        var agent = Get<UnityEngine.AI.NavMeshAgent>(go);
        agent.agentTypeID = chef.agentTypeID;
        agent.radius = 0.35f;
        agent.height = 1.4f;
        agent.obstacleAvoidanceType = UnityEngine.AI.ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        var rescuer = Get<Rescuer>(go);
        var so = new SerializedObject(rescuer);
        so.FindProperty("body").objectReferenceValue = body.transform;
        so.FindProperty("tail").objectReferenceValue = tail.transform;
        so.FindProperty("hold").objectReferenceValue = hold.transform;
        so.FindProperty("earLeft").objectReferenceValue = ears[0];
        so.FindProperty("earRight").objectReferenceValue = ears[1];
        so.FindProperty("homePoint").vector3Value = DogHome;
        so.ApplyModifiedPropertiesWithoutUndo();

        go.transform.position = DogHome;
        go.transform.rotation = Quaternion.Euler(0f, 200f, 0f);   // facing the camera, by his table
        go.transform.localScale = Vector3.one * DogSize;
    }

    // Into the scene's catalogue (and ConfigureShop's list, for a rebuild): level 6 is the cafe's 4th tier.
    static void AddRescuerToShop(GameObject group)
    {
        var shop = Object.FindFirstObjectByType<CafeShop>(FindObjectsInactive.Include);
        var so = new SerializedObject(shop);
        var list = so.FindProperty("upgrades");
        SerializedProperty entry = null;
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == "rescuer") entry = list.GetArrayElementAtIndex(i);
        if (entry == null)
        {
            list.arraySize++;
            entry = list.GetArrayElementAtIndex(list.arraySize - 1);
        }
        entry.FindPropertyRelative("id").stringValue = "rescuer";
        entry.FindPropertyRelative("title").stringValue = "Biscuit the Pup";
        entry.FindPropertyRelative("blurb").stringValue = "Saves food before it burns";
        entry.FindPropertyRelative("price").intValue = 150;
        entry.FindPropertyRelative("level").intValue = 4;
        entry.FindPropertyRelative("atLevel").intValue = 0;
        entry.FindPropertyRelative("kind").enumValueIndex = (int)UpgradeKind.Staff;
        entry.FindPropertyRelative("isHat").boolValue = false;
        var show = entry.FindPropertyRelative("show");
        show.arraySize = 1;
        show.GetArrayElementAtIndex(0).objectReferenceValue = group;
        entry.FindPropertyRelative("hide").arraySize = 0;
        foreach (var perk in new[] { "extraCustomers", "tipJar" }) entry.FindPropertyRelative(perk).intValue = 0;
        foreach (var perk in new[] { "patienceBonus", "chefSpeed", "cookSpeed" }) entry.FindPropertyRelative(perk).floatValue = 0f;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(shop);
    }
}
