// What the human player needs to see on the pitch (not in the original, which colours the controlled player's name):
//  * a marker (a down pointing triangle in the gamer's colour, with the player's name) above the controlled player,
//  * a ring at his feet,
//  * an arrow at his feet in the direction the analog stick points (length = how far it is pushed),
//  * the pass / shot power bar under him while a pass or shot button is held (the gauge the power is computed from).
// Drawn as a screen overlay (IMGUI, pixels) at the interpolated position of the player, so it never hides behind
// bodies and needs no shaders.

using GameplayFootball.Blunted;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;
using Vector3 = UnityEngine.Vector3;

namespace GameplayFootball.Runtime
{
    public sealed class ControlOverlay
    {
        readonly Match match;
        readonly HumanGamer gamer;
        readonly TouchControls touch;
        readonly IHIDevice controller;

        Player player;
        BVector3 posPrev, posCur;
        float switchFlash; // time of the last player switch (marker pops)
        GUIStyle nameStyle;

        public ControlOverlay(Match match, HumanGamer gamer, TouchControls touch, IHIDevice controller)
        {
            this.match = match;
            this.gamer = gamer;
            this.touch = touch;
            this.controller = controller;
        }

        /// <summary>Call after every simulation step.</summary>
        public void Snapshot()
        {
            Player selected = gamer.GetSelectedPlayer();
            if (selected != player)
            {
                player = selected;
                if (player != null) posPrev = posCur = player.GetPosition();
                switchFlash = Time.unscaledTime;
                return;
            }
            if (player == null) return;
            posPrev = posCur;
            posCur = player.GetPosition();
        }

        static Color GamerColor(e_PlayerColor c)
        {
            switch (c)
            {
                case e_PlayerColor.e_PlayerColor_Green: return new Color(0.35f, 1.0f, 0.45f);
                case e_PlayerColor.e_PlayerColor_Red: return new Color(1.0f, 0.35f, 0.3f);
                case e_PlayerColor.e_PlayerColor_Yellow: return new Color(1.0f, 0.9f, 0.25f);
                case e_PlayerColor.e_PlayerColor_Purple: return new Color(0.8f, 0.45f, 1.0f);
                default: return new Color(0.25f, 0.8f, 1.0f);
            }
        }

        static bool Project(Camera cam, BVector3 p, out Vector2 gui)
        {
            Vector3 s = cam.WorldToScreenPoint(p.ToUnity());
            gui = new Vector2(s.x, Screen.height - s.y);
            return s.z > 0.1f;
        }

        /// <summary>Call from OnGUI with an identity GUI matrix. alpha = the render position between the last two steps.</summary>
        public void Draw(Camera cam, float alpha)
        {
            if (cam == null || player == null || !player.IsActive()) return;
            float mm = DeviceLayout.PxPerMm;
            Color old = GUI.color;
            Matrix4x4 oldMatrix = GUI.matrix;
            Color color = GamerColor(gamer.GetPlayerColor());

            BVector3 pos = posPrev + (posCur - posPrev) * alpha;
            pos.z = 0;
            if (!Project(cam, pos, out Vector2 feet)) return;

            // ring at the feet: an ellipse with the pitch's perspective
            const float ringRadius = 0.65f;
            Vector3 camRight = cam.transform.right;
            BVector3 right = new BVector3(camRight.x, camRight.z, 0).GetNormalized(new BVector3(1, 0, 0)); // Unity (x, z) -> pitch (x, y)
            BVector3 depth = new BVector3(-right.y, right.x, 0);
            if (Project(cam, pos + right * ringRadius, out Vector2 r1) && Project(cam, pos - right * ringRadius, out Vector2 r2) &&
                Project(cam, pos + depth * ringRadius, out Vector2 d1) && Project(cam, pos - depth * ringRadius, out Vector2 d2))
            {
                float w = (r1 - r2).magnitude, h = Mathf.Max(Mathf.Abs(d1.y - d2.y), w * 0.15f);
                GUI.color = new Color(color.r, color.g, color.b, 0.85f);
                GUI.DrawTexture(new Rect(feet.x - w * 0.5f, feet.y - h * 0.5f, w, h), UiTextures.Ring);
            }

            // arrow: where the stick points (the device the game reads; touch: the stick right now, no step delay)
            Vector2 stick = Vector2.zero;
            if (touch != null && touch.visible && touch.StickActive) stick = touch.Stick;
            else if (controller != null)
            {
                BVector3 d = controller.GetDirection();
                stick = new Vector2(d.x, d.y);
            }
            float deflection = Mathf.Clamp01(stick.magnitude);
            if (deflection > 0.15f)
            {
                BVector3 dir = new BVector3(stick.x, stick.y, 0).GetNormalized(0);
                float length = 1.1f + 1.3f * deflection; // metres on the pitch
                if (Project(cam, pos + dir * 0.75f, out Vector2 a) && Project(cam, pos + dir * (0.75f + length), out Vector2 b))
                {
                    Vector2 ab = b - a;
                    float thickness = 3.2f * mm;
                    float angle = Mathf.Atan2(ab.y, ab.x) * Mathf.Rad2Deg;
                    GUIUtility.RotateAroundPivot(angle, a);
                    GUI.color = new Color(0, 0, 0, 0.35f);
                    GUI.DrawTexture(new Rect(a.x + 0.4f * mm, a.y - thickness * 0.5f + 0.4f * mm, Mathf.Max(ab.magnitude, 4 * mm), thickness), UiTextures.Arrow);
                    GUI.color = new Color(1, 1, 1, 0.55f + 0.4f * deflection);
                    GUI.DrawTexture(new Rect(a.x, a.y - thickness * 0.5f, Mathf.Max(ab.magnitude, 4 * mm), thickness), UiTextures.Arrow);
                    GUI.matrix = oldMatrix;
                }
            }

            // marker above the head
            float height = player.GetPlayerData().GetHeight();
            if (Project(cam, pos + new BVector3(0, 0, height + 0.45f), out Vector2 head))
            {
                float pop = 1.0f + 0.35f * Mathf.Clamp01(1.0f - (Time.unscaledTime - switchFlash) / 0.25f);
                float size = 4.2f * mm * pop;
                float bob = Mathf.Sin(Time.unscaledTime * 5.0f) * 0.5f * mm;
                Rect tri = new Rect(head.x - size * 0.5f, head.y - size + bob, size, size);
                GUI.color = new Color(0, 0, 0, 0.45f);
                GUI.DrawTexture(new Rect(tri.x - 0.35f * mm, tri.y - 0.35f * mm, tri.width + 0.7f * mm, tri.height + 0.7f * mm), UiTextures.TriangleDown);
                GUI.color = color;
                GUI.DrawTexture(tri, UiTextures.TriangleDown);

                if (nameStyle == null)
                {
                    nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold, wordWrap = false };
                }
                nameStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(2.3f * mm));
                string name = player.GetPlayerData().GetLastName();
                Rect nameRect = new Rect(head.x - 20 * mm, tri.y - 4.0f * mm, 40 * mm, 3.6f * mm);
                nameStyle.normal.textColor = new Color(0, 0, 0, 0.7f);
                GUI.color = Color.white;
                GUI.Label(new Rect(nameRect.x + 0.25f * mm, nameRect.y + 0.25f * mm, nameRect.width, nameRect.height), name, nameStyle);
                nameStyle.normal.textColor = Color.white;
                GUI.Label(nameRect, name, nameStyle);
            }

            // power bar
            HumanController hc = gamer.GetHumanController();
            if (hc != null && hc.GetActionMode() == 2)
            {
                float gauge = hc.GetGaugeFactor();
                Color fill;
                switch (hc.GetActionButton())
                {
                    case e_ButtonFunction.e_ButtonFunction_Shot: fill = new Color(1.0f, 0.35f, 0.3f); break;
                    case e_ButtonFunction.e_ButtonFunction_HighPass: fill = new Color(1.0f, 0.62f, 0.2f); break;
                    case e_ButtonFunction.e_ButtonFunction_LongPass: fill = new Color(1.0f, 0.85f, 0.25f); break;
                    default: fill = new Color(0.3f, 0.9f, 0.4f); break;
                }
                float bw = 17 * mm, bh = 2.4f * mm;
                Rect bar = new Rect(feet.x - bw * 0.5f, feet.y + 3.5f * mm, bw, bh);
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.DrawTexture(new Rect(bar.x - 0.4f * mm, bar.y - 0.4f * mm, bar.width + 0.8f * mm, bar.height + 0.8f * mm), UiTextures.RoundRect);
                if (gauge > 0.001f)
                {
                    GUI.color = fill;
                    GUI.DrawTexture(new Rect(bar.x, bar.y, Mathf.Max(bar.width * gauge, bh), bar.height), UiTextures.RoundRect);
                }
                GUI.color = new Color(1, 1, 1, 0.55f);
                for (int i = 1; i <= 3; i++)
                {
                    float x = bar.x + bar.width * i / 4.0f;
                    GUI.DrawTexture(new Rect(x - 0.15f * mm, bar.y, 0.3f * mm, bar.height), Texture2D.whiteTexture);
                }
            }

            GUI.color = old;
            GUI.matrix = oldMatrix;
        }
    }
}
