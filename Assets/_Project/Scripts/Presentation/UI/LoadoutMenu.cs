using System;
using Attrition.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Attrition.Presentation
{
    /// <summary>Pre-match screen: choose one of the eight weapons (with its real stats) and a side, then deploy.</summary>
    public sealed class LoadoutMenu : MonoBehaviour
    {
        public UIDocument Document;
        VisualElement _root;
        byte _weapon;
        TeamId _team = TeamId.Blue;
        Action<byte, TeamId> _onDeploy;
        Label _details;

        public void Show(WeaponDefinition[] defs, Action<byte, TeamId> onDeploy)
        {
            _onDeploy = onDeploy;
            if (Document == null) Document = GetComponent<UIDocument>();
            var host = Document.rootVisualElement;
            _root = new VisualElement();
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            _root.style.backgroundColor = new Color(0.05f, 0.06f, 0.05f, 0.94f);
            _root.style.paddingLeft = 40; _root.style.paddingTop = 30; _root.style.paddingRight = 40;
            host.Add(_root);

            var title = new Label("ATTRITION — Sarvan Valley    250 vs 250    No respawns");
            title.style.fontSize = 30; title.style.color = new Color(0.9f, 0.92f, 0.85f); title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _root.Add(title);

            var stats = WeaponCatalog.CreateDefault(Unity.Collections.Allocator.Temp);
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row; grid.style.flexWrap = Wrap.Wrap; grid.style.marginTop = 20;
            for (int i = 0; i < WeaponCatalog.Count; i++)
            {
                byte id = (byte)i;
                var w = stats[i];
                string name = defs != null && i < defs.Length && defs[i] != null ? defs[i].DisplayName : w.Class.ToString();
                var card = new Button(() => Select(id, stats)) { text = $"{name}\n{w.Class}  {w.FireMode}\n{w.MagazineSize} rds  {w.Mass:F1} kg" };
                card.style.width = 230; card.style.height = 110; card.style.marginRight = 12; card.style.marginBottom = 12;
                card.style.fontSize = 17; card.style.whiteSpace = WhiteSpace.Normal;
                grid.Add(card);
            }
            _root.Add(grid);
            _details = new Label();
            _details.style.fontSize = 18; _details.style.color = new Color(0.85f, 0.87f, 0.8f); _details.style.whiteSpace = WhiteSpace.Normal;
            _root.Add(_details);
            Select(0, stats);
            stats.Dispose();

            var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.marginTop = 16;
            var teamBtn = new Button(); teamBtn.text = "Side: BLUE (west)";
            teamBtn.clicked += () => { _team = _team == TeamId.Blue ? TeamId.Red : TeamId.Blue; teamBtn.text = _team == TeamId.Blue ? "Side: BLUE (west)" : "Side: RED (east)"; };
            var deploy = new Button(() => { _root.RemoveFromHierarchy(); _onDeploy?.Invoke(_weapon, _team); }) { text = "DEPLOY" };
            foreach (var b in new[] { teamBtn, deploy }) { b.style.fontSize = 22; b.style.height = 64; b.style.width = 260; b.style.marginRight = 16; row.Add(b); }
            _root.Add(row);
        }

        void Select(byte id, Unity.Collections.NativeArray<WeaponStats> stats)
        {
            _weapon = id;
            if (!stats.IsCreated) return;
            var w = stats[id];
            _details.text = $"Selected: {w.Class}  |  {w.RoundsPerMinute:F0} rpm  |  effective {w.EffectiveRange:F0} m  |  optic x{w.OpticZoom:F1}  |  " +
                            $"reload {w.ReloadTimeTactical:F1}/{w.ReloadTimeEmpty:F1} s  |  recoil {w.RecoilVertical:F2}°  |  ADS {w.AdsTime:F2} s";
        }
    }
}
