using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Generates AC_Soldier, the Animator controller of every third-person soldier, from the mocap clips in
    /// Assets/_Project/Art/Animations/Soldier. The controller implements the parameter contract of SoldierVisual:
    ///
    ///  Base layer
    ///   Locomotion  1D blend on StanceValue (0 stand, 1 crouch, 2 prone):
    ///      stand  -> 1D on Mobility: injured 2D tree | normal 2D tree (Strafe, Speed): idle, walk, fast walk, jog,
    ///                run, sprint, walk back, strafes (run strafes = strafe clips played faster)
    ///      crouch -> 2D: idle, walk, walk back, strafe left/right
    ///      prone  -> 2D: idle, crawl forward / backward (reversed) / sideways
    ///   Vault / Climb / Ladder / Drop  (Traversal int)
    ///   Downed  (HealthState == Incapacitated)
    ///   Dead    (HealthState == Dead): forward / backward fall by DeathVariant, mirrored copies for variety
    /// Thresholds are the clips' measured ground speeds (written by the art pipeline next to each FBX) so the feet
    /// do not slide; the in-between speeds of the simulation blend neighbouring clips.
    /// </summary>
    public static class SoldierAnimatorBuilder
    {
        public const string ClipFolder = "Assets/_Project/Art/Animations/Soldier";
        public const string ControllerPath = "Assets/_Project/Generated/Animation/AC_Soldier.controller";

        [System.Serializable] class ClipMeta { public string clip; public float speed; public bool loop; public float seconds; }

        [MenuItem("Attrition/Art/Build Soldier Animator", priority = 21)]
        public static AnimatorController Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));
            var clips = LoadClips();
            if (clips.Count == 0) { Debug.LogWarning("SoldierAnimatorBuilder: no clips found in " + ClipFolder); return null; }
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var f in new[] { "Speed", "Strafe", "MoveSpeed", "AimPitch", "StanceValue", "Ads", "Breath", "Mobility" })
                ac.AddParameter(f, AnimatorControllerParameterType.Float);
            foreach (var i in new[] { "Action", "Traversal", "HealthState", "DeathVariant" })
                ac.AddParameter(i, AnimatorControllerParameterType.Int);
            foreach (var t in new[] { "Fire", "Hit", "Die" })
                ac.AddParameter(t, AnimatorControllerParameterType.Trigger);
            // Mobility defaults to 1 (healthy)
            var ps = ac.parameters;
            for (int i = 0; i < ps.Length; i++) if (ps[i].name == "Mobility") ps[i].defaultFloat = 1f;
            ac.parameters = ps;

            var layer = ac.layers[0];
            layer.iKPass = false;
            var sm = layer.stateMachine;
            var meta = LoadMeta();
            float Spd(string n, float fallback) => meta.TryGetValue(n, out var m) && m.speed > 0.05f ? m.speed : fallback;

            // ---------------------------------------------------------------- locomotion
            var loco = sm.AddState("Locomotion", new Vector3(300, 0, 0));
            var stance = NewTree(ac, "Stance", BlendTreeType.Simple1D, "StanceValue");
            loco.motion = stance;
            loco.iKOnFeet = true;
            loco.writeDefaultValues = false;
            sm.defaultState = loco;

            var standMob = stance.CreateBlendTreeChild(0f);
            Setup(standMob, "StandMobility", BlendTreeType.Simple1D, "Mobility");
            var injured = standMob.CreateBlendTreeChild(0.35f);
            var normal = standMob.CreateBlendTreeChild(0.75f);
            Setup(injured, "StandInjured", BlendTreeType.FreeformDirectional2D, "Strafe", "Speed");
            Setup(normal, "Stand", BlendTreeType.FreeformDirectional2D, "Strafe", "Speed");

            float walk = Spd("A_Walk", 1.4f), walkFast = Spd("A_WalkFast", 1.75f), jog = Spd("A_Jog", 2.8f), run = Spd("A_Run", 3.6f), sprint = Spd("A_Sprint", 5.6f);
            if (walkFast <= walk + 0.1f) walkFast = walk + 0.35f;
            if (jog <= walkFast + 0.2f) jog = walkFast + 0.8f;
            if (run <= jog + 0.2f) run = jog + 0.7f;
            if (sprint <= run + 0.3f) sprint = run + 1.8f;
            float back = Spd("A_WalkBack", 1.2f), strafe = Spd("A_StrafeLeft", 1.2f);
            Add2D(normal, clips, "A_Idle", 0f, 0f);
            Add2D(normal, clips, "A_Walk", 0f, walk);
            Add2D(normal, clips, "A_WalkFast", 0f, walkFast);
            Add2D(normal, clips, "A_Jog", 0f, jog);
            Add2D(normal, clips, "A_Run", 0f, run);
            Add2D(normal, clips, "A_Sprint", 0f, sprint);
            Add2D(normal, clips, "A_WalkBack", 0f, -back);
            Add2D(normal, clips, "A_WalkBack", 0f, -back * 1.9f, 1.8f);
            Add2D(normal, clips, "A_StrafeLeft", -strafe, 0f);
            Add2D(normal, clips, "A_StrafeRight", strafe, 0f);
            Add2D(normal, clips, "A_StrafeLeft", -strafe * 2.2f, 0f, 2f);
            Add2D(normal, clips, "A_StrafeRight", strafe * 2.2f, 0f, 2f);

            float wInj = Spd("A_WalkInjured", 0.9f), rInj = Spd("A_RunInjured", 2.2f);
            Add2D(injured, clips, "A_Idle", 0f, 0f);
            Add2D(injured, clips, "A_WalkInjured", 0f, wInj);
            Add2D(injured, clips, "A_RunInjured", 0f, Mathf.Max(rInj, wInj + 0.6f));
            Add2D(injured, clips, "A_WalkBack", 0f, -back * 0.7f, 0.7f);
            Add2D(injured, clips, "A_StrafeLeft", -strafe * 0.7f, 0f, 0.7f);
            Add2D(injured, clips, "A_StrafeRight", strafe * 0.7f, 0f, 0.7f);

            var crouch = stance.CreateBlendTreeChild(1f);
            Setup(crouch, "Crouch", BlendTreeType.FreeformDirectional2D, "Strafe", "Speed");
            float cw = Spd("A_CrouchWalk", 1.0f), cb = Spd("A_CrouchWalkBack", 0.9f), cs = Spd("A_CrouchStrafeRight", 0.9f);
            Add2D(crouch, clips, "A_CrouchIdle", 0f, 0f);
            Add2D(crouch, clips, "A_CrouchWalk", 0f, cw);
            Add2D(crouch, clips, "A_CrouchWalk", 0f, cw * 1.6f, 1.5f);
            Add2D(crouch, clips, "A_CrouchWalkBack", 0f, -cb);
            Add2D(crouch, clips, "A_CrouchStrafeRight", cs, 0f);
            Add2D(crouch, clips, "A_CrouchStrafeLeft", -cs, 0f);

            var prone = stance.CreateBlendTreeChild(2f);
            Setup(prone, "Prone", BlendTreeType.FreeformDirectional2D, "Strafe", "Speed");
            float pc = Spd("A_ProneCrawl", 0.45f);
            Add2D(prone, clips, "A_ProneIdle", 0f, 0f);
            Add2D(prone, clips, "A_ProneCrawl", 0f, pc);
            Add2D(prone, clips, "A_ProneCrawl", 0f, -pc, -1f);
            Add2D(prone, clips, "A_ProneCrawl", pc, 0f, 0.8f);
            Add2D(prone, clips, "A_ProneCrawl", -pc, 0f, 0.8f);

            // ---------------------------------------------------------------- traversal (Traversal int: 2 vault, 3 climb, 4 ladder, 6 drop)
            AddIntState(ac, sm, loco, clips, "Vault", "A_Vault", "Traversal", 2, new Vector3(650, -120, 0), 1.25f);
            AddIntState(ac, sm, loco, clips, "Climb", "A_Climb", "Traversal", 3, new Vector3(650, -40, 0), 1.1f);
            AddIntState(ac, sm, loco, clips, "Ladder", "A_Ladder", "Traversal", 4, new Vector3(650, 40, 0), 1f);
            AddIntState(ac, sm, loco, clips, "Drop", "A_JumpInPlace", "Traversal", 6, new Vector3(650, 120, 0), 1.3f);

            // ---------------------------------------------------------------- downed / dead
            var downed = sm.AddState("Downed", new Vector3(300, 220, 0));
            downed.motion = Clip(clips, "A_ProneIdle");
            downed.speed = 0.35f;
            var toDowned = sm.AddAnyStateTransition(downed);
            toDowned.AddCondition(AnimatorConditionMode.Equals, 4, "HealthState");
            toDowned.duration = 0.45f; toDowned.hasExitTime = false; toDowned.canTransitionToSelf = false;
            // a downed soldier being treated (UnderTreatment = 5) stays on the ground
            var toTreated = sm.AddAnyStateTransition(downed);
            toTreated.AddCondition(AnimatorConditionMode.Equals, 5, "HealthState");
            toTreated.duration = 0.45f; toTreated.hasExitTime = false; toTreated.canTransitionToSelf = false;
            var fromDowned = downed.AddTransition(loco);
            fromDowned.AddCondition(AnimatorConditionMode.Less, 4, "HealthState");
            fromDowned.duration = 0.6f; fromDowned.hasExitTime = false;

            var dead = sm.AddState("Dead", new Vector3(300, 320, 0));
            var deathTree = NewTree(ac, "Death", BlendTreeType.Simple1D, "DeathVariant");
            deathTree.useAutomaticThresholds = false;
            AddChild(deathTree, Clip(clips, "A_DeathForward"), 0f);
            AddChild(deathTree, Clip(clips, "A_DeathBackward"), 1f);
            dead.motion = deathTree;
            dead.writeDefaultValues = false;
            var toDead = sm.AddAnyStateTransition(dead);
            toDead.AddCondition(AnimatorConditionMode.Equals, 6, "HealthState");
            toDead.duration = 0.12f; toDead.hasExitTime = false; toDead.canTransitionToSelf = false;

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"Attrition: soldier animator built with {clips.Count} clips -> {ControllerPath}");
            return ac;
        }

        static Dictionary<string, AnimationClip> LoadClips()
        {
            var map = new Dictionary<string, AnimationClip>();
            if (!AssetDatabase.IsValidFolder(ClipFolder)) return map;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ClipFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                    if (!c.name.StartsWith("__preview__")) map[c.name] = c;
            }
            return map;
        }

        static Dictionary<string, ClipMeta> LoadMeta()
        {
            var map = new Dictionary<string, ClipMeta>();
            if (!Directory.Exists(ClipFolder)) return map;
            foreach (var f in Directory.GetFiles(ClipFolder, "*.json"))
            {
                try { var m = JsonUtility.FromJson<ClipMeta>(File.ReadAllText(f)); if (m != null && !string.IsNullOrEmpty(m.clip)) map[m.clip] = m; }
                catch (System.Exception e) { Debug.LogWarning("clip meta " + f + ": " + e.Message); }
            }
            return map;
        }

        static AnimationClip Clip(Dictionary<string, AnimationClip> clips, string name)
        {
            if (clips.TryGetValue(name, out var c)) return c;
            Debug.LogWarning("SoldierAnimatorBuilder: missing clip " + name);
            return null;
        }

        static BlendTree NewTree(AnimatorController ac, string name, BlendTreeType type, string px, string py = null)
        {
            var t = new BlendTree();
            AssetDatabase.AddObjectToAsset(t, ac);
            Setup(t, name, type, px, py);
            return t;
        }

        static void Setup(BlendTree t, string name, BlendTreeType type, string px, string py = null)
        {
            t.name = name;
            t.hideFlags = HideFlags.HideInHierarchy;
            t.blendType = type;
            t.blendParameter = px;
            if (py != null) t.blendParameterY = py;
            t.useAutomaticThresholds = false;
        }

        static void AddChild(BlendTree t, Motion m, float threshold)
        {
            if (m == null) return;
            t.AddChild(m, threshold);
        }

        static void Add2D(BlendTree t, Dictionary<string, AnimationClip> clips, string clip, float x, float y, float timeScale = 1f)
        {
            var c = Clip(clips, clip);
            if (c == null) return;
            t.AddChild(c, new Vector2(x, y));
            if (Mathf.Abs(timeScale - 1f) > 1e-3f)
            {
                var ch = t.children;
                ch[ch.Length - 1].timeScale = timeScale;
                t.children = ch;
            }
        }

        static void AddIntState(AnimatorController ac, AnimatorStateMachine sm, AnimatorState back, Dictionary<string, AnimationClip> clips,
            string name, string clip, string param, int value, Vector3 pos, float speed)
        {
            var st = sm.AddState(name, pos);
            st.motion = Clip(clips, clip);
            st.speed = speed;
            st.writeDefaultValues = false;
            var tin = sm.AddAnyStateTransition(st);
            tin.AddCondition(AnimatorConditionMode.Equals, value, param);
            tin.AddCondition(AnimatorConditionMode.Less, 4, "HealthState");
            tin.duration = 0.12f; tin.hasExitTime = false; tin.canTransitionToSelf = false;
            var tout = st.AddTransition(back);
            tout.AddCondition(AnimatorConditionMode.NotEqual, value, param);
            tout.duration = 0.25f; tout.hasExitTime = false;
        }
    }
}
