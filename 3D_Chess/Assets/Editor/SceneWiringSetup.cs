using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Whisper;

/// <summary>
/// Puts the pieces built this session into MainScene: the chess engine, the wand on the
/// right controller, and the wand's glow bound to the voice source.
///
/// Idempotent - running it twice reuses what is already there.
/// </summary>
public static class SceneWiringSetup
{
    private const string ScenePath = "Assets/Scenes/MainScene.unity";
    private const string WandModel = "Assets/Models/ElderWand/ElderWand.fbx";
    private const string WandMaterial = "Assets/Models/ElderWand/ElderWand.mat";
    private const string AnchorName = "RightControllerInHandAnchor";
    private const string WandName = "ElderWand";

    /// <summary>Show the coloured local axes on the wand, for describing rotations by eye.</summary>
    private const bool ShowDebugAxes = true;

    /// <summary>
    /// Shift in the wand's OWN axes, in metres. X runs along the shaft: negative moves the
    /// grip up towards the fingers, positive slides it down past the wrist (established by
    /// testing). Y and Z lift and shift it sideways relative to the hand.
    /// </summary>
    private static readonly Vector3 GripOffset = new Vector3(-0.10f, 0.05f, 0f);

    [MenuItem("Wizard Chess/Wire up scene")]
    public static void Run()
    {
        // Import settings + material first; the instantiated model depends on them.
        ElderWandSetup.Run();

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        int done = 0, skipped = 0;

        // ---- 1. Engine ------------------------------------------------------
        GameManager gm = Object.FindObjectOfType<GameManager>(true);
        if (gm == null) { Debug.LogError("[Wiring] No GameManager found."); return; }

        if (gm.GetComponent<ChessAIController>() == null)
        {
            gm.gameObject.AddComponent<ChessAIController>();
            Debug.Log($"[Wiring] ChessAIController added to '{gm.name}'."); done++;
        }
        else { Debug.Log("[Wiring] ChessAIController already present."); skipped++; }

        // ---- 2. Silence the on-device Whisper -------------------------------
        // Its model file was deleted, so initOnAwake would fail every launch.
        WhisperManager whisper = Object.FindObjectOfType<WhisperManager>(true);
        if (whisper != null && whisper.enabled)
        {
            whisper.enabled = false;
            EditorUtility.SetDirty(whisper);
            Debug.Log($"[Wiring] WhisperManager on '{whisper.name}' disabled (model file is gone)."); done++;
        }
        else { Debug.Log("[Wiring] WhisperManager already disabled or absent."); skipped++; }

        RemoteWhisperVoiceSource remote = Object.FindObjectOfType<RemoteWhisperVoiceSource>(true);
        if (remote == null) Debug.LogWarning("[Wiring] No RemoteWhisperVoiceSource in the scene.");

        // ---- 3. Wand on the right controller --------------------------------
        Transform anchor = FindByName(AnchorName);
        if (anchor == null) { Debug.LogError($"[Wiring] '{AnchorName}' not found."); return; }

        Transform wand = anchor.Find(WandName);
        if (wand == null)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(WandModel);
            if (model == null) { Debug.LogError($"[Wiring] Model missing: {WandModel}"); return; }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model, anchor);
            inst.name = WandName;
            wand = inst.transform;
            Debug.Log("[Wiring] Wand instantiated."); done++;
        }
        else { Debug.Log("[Wiring] Wand already present."); skipped++; }

        // The mesh runs along local +X; the controller points along +Z.
        // Slide the wand along its own length so it is gripped nearer the butt end.
        // localPosition is in the PARENT's space, so the offset has to be rotated into it.
        wand.localPosition = wand.localRotation * GripOffset;
        // -90 about Y aims the mesh (local +X) along the controller's forward (+Z);
        // the extra 90 about the wand's own Z is the roll correction from testing in VR.
        wand.localRotation = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 0f, 225f);
        // The FBX carries a x100 root scale (authored in centimetres). The import scale
        // already sizes the MESH to 0.35 m, so leaving the root alone gave a 35 m wand.
        wand.localScale = Vector3.one;

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(WandMaterial);
        foreach (Renderer r in wand.GetComponentsInChildren<Renderer>())
            if (mat != null) { r.sharedMaterial = mat; EditorUtility.SetDirty(r); }

        // ---- 4. Tip light, positioned from the actual mesh bounds ------------
        Renderer wandRenderer = wand.GetComponentInChildren<Renderer>();
        Transform tip = wand.Find("Tip");
        if (tip == null)
        {
            GameObject t = new GameObject("Tip");
            t.transform.SetParent(wand, false);
            tip = t.transform;
            Light l = t.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 0.6f;
            l.intensity = 0f;
            l.enabled = false;
            Debug.Log("[Wiring] Tip light created."); done++;
        }
        MeshFilter tipMesh = wand.GetComponentInChildren<MeshFilter>();
        if (tipMesh != null && tipMesh.sharedMesh != null)
        {
            // The mesh runs along its own local X (measured: 0.35 x 0.02 x 0.02). min.x is
            // the thin end; max.x is the knobbly handle, which is where the glow sat before.
            Bounds lb = tipMesh.sharedMesh.bounds;
            Vector3 localEnd = new Vector3(lb.min.x, lb.center.y, lb.center.z);
            tip.position = tipMesh.transform.TransformPoint(localEnd);
            Debug.Log($"[Wiring] Tip placed at mesh end, local {localEnd}, world {tip.position}.");
        }

        // ---- 4b. Debug axes, toggled by ShowDebugAxes above -----------------
        DebugAxisGizmo gizmo = wand.GetComponent<DebugAxisGizmo>();
        if (ShowDebugAxes && gizmo == null)
        {
            wand.gameObject.AddComponent<DebugAxisGizmo>();
            Debug.Log("[Wiring] DebugAxisGizmo added (red=X, green=Y, blue=Z)."); done++;
        }
        else if (!ShowDebugAxes && gizmo != null)
        {
            Object.DestroyImmediate(gizmo);
            Transform axes = wand.Find("DebugAxes");
            if (axes != null) Object.DestroyImmediate(axes.gameObject);
            Debug.Log("[Wiring] DebugAxisGizmo removed."); done++;
        }

        // ---- 4c. Floating transcript in the Harry Potter font ----------------
        TMPro.TMP_FontAsset harry = HarryFontSetup.Run();
        FloatingTranscriptPopup popup = Object.FindObjectOfType<FloatingTranscriptPopup>(true);
        if (popup != null && harry != null)
        {
            SerializedObject pso = new SerializedObject(popup);
            pso.FindProperty("font").objectReferenceValue = harry;
            pso.ApplyModifiedProperties();
            Debug.Log("[Wiring] Transcript popup set to the dynamic Harry font."); done++;
        }
        else if (popup == null) Debug.LogWarning("[Wiring] No FloatingTranscriptPopup in the scene.");

        // ---- 5. Glowing core + sparkles at the tip ---------------------------
        WandFxSetup.Build(tip, out Transform core, out ParticleSystem sparkles);
        Debug.Log("[Wiring] Tip core and sparkles built."); done++;

        // ---- 6. Glow, bound to the voice source ------------------------------
        WandTipGlow glow = wand.GetComponent<WandTipGlow>() ?? wand.gameObject.AddComponent<WandTipGlow>();
        SerializedObject so = new SerializedObject(glow);
        so.FindProperty("core").objectReferenceValue = core;
        so.FindProperty("coreRenderer").objectReferenceValue = core.GetComponent<Renderer>();
        so.FindProperty("sparkles").objectReferenceValue = sparkles;
        so.FindProperty("wandRenderer").objectReferenceValue = wandRenderer;
        so.FindProperty("tipLight").objectReferenceValue = tip.GetComponent<Light>();
        so.FindProperty("voiceSource").objectReferenceValue = remote;
        so.ApplyModifiedProperties();

        if (remote != null)
        {
            RewireEvent(remote.onListenStart, glow, nameof(WandTipGlow.GlowOn));
            RewireEvent(remote.onListenStop, glow, nameof(WandTipGlow.GlowOff));
            EditorUtility.SetDirty(remote);
            Debug.Log("[Wiring] onListenStart/Stop bound to the wand glow."); done++;
        }

        // ---- 7. Fake light spill onto the real room -------------------------
        WandLightSpill spill = tip.GetComponent<WandLightSpill>() ?? tip.gameObject.AddComponent<WandLightSpill>();
        SerializedObject spillSo = new SerializedObject(spill);
        spillSo.FindProperty("tip").objectReferenceValue = tip;
        spillSo.FindProperty("glow").objectReferenceValue = glow;
        spillSo.FindProperty("voiceSource").objectReferenceValue = remote;
        spillSo.ApplyModifiedProperties();
        Debug.Log("[Wiring] WandLightSpill wired (MRUK light pool)."); done++;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"WIRING_OK changed={done} alreadyOk={skipped}");
    }

    /// <summary>Replaces any earlier binding so repeat runs do not stack duplicates.</summary>
    private static void RewireEvent(UnityEvent evt, WandTipGlow target, string method)
    {
        for (int i = evt.GetPersistentEventCount() - 1; i >= 0; i--)
            if (evt.GetPersistentTarget(i) is WandTipGlow)
                UnityEventTools.RemovePersistentListener(evt, i);

        UnityAction call = method == nameof(WandTipGlow.GlowOn)
            ? new UnityAction(target.GlowOn)
            : new UnityAction(target.GlowOff);
        UnityEventTools.AddVoidPersistentListener(evt, call);
    }

    private static Transform FindByName(string name)
    {
        foreach (Transform t in Object.FindObjectsOfType<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
