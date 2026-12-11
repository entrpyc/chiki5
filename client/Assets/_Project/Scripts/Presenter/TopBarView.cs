#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Chiki.Client.Driver;
using Chiki.Client.Screens;
using Chiki.Client.Text;
using Chiki.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Chiki.Client.Presenter
{
    /// <summary>What the top bar shows of the run: the equipped Charms, the held Imprints and the content that names them.</summary>
    public sealed record HeldItems(IReadOnlyList<string> Charms, IReadOnlyList<string> Imprints, RunContent? Content)
    {
        public static readonly HeldItems None = new HeldItems(new string[0], new string[0], null);
    }

    /// <summary>
    /// The bar along the top of the battle, laid out as the artist's top-bar reference (version
    /// D) on the plain strip art: the node banner hanging at its left with the encounter's node
    /// icon, then the run's ARD, Essence, CRP and Base DMG (PRD 3.8.1, 3.2.16), each beside its
    /// icon, then the two equipped Charms (PRD 3.9.6) and the held Imprints left to right
    /// (PRD 3.9.3). Base DMG has no icon yet and is written out with its name.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TopBarView : MonoBehaviour, IBattlePresenter
    {
        public const string UiKind = "ui";
        public const string BarId = "top-bar";
        public const string BannerId = "top-bar-banner";
        public const string ArdIconId = "top-bar-ard";
        public const string EssenceIconId = "top-bar-essence";
        public const string CrpIconId = "top-bar-crp";

        /// <summary>The node icon on the banner is this prefix and the node type's id (<c>top-bar-node-normal-battle</c>).</summary>
        public const string NodeIconIdPrefix = "top-bar-node-";

        /// <summary>The bar art, 2560 by 110 on the battle reference, which the 1080p canvas shows at three quarters.</summary>
        public static readonly Vector2 BarSize = new Vector2(1920f, 82.5f);

        /// <summary>The banner art, 230 by 260 at twice the reference's size, hanging from the top edge at the bar's left.</summary>
        public static readonly Vector2 BannerSize = new Vector2(86.25f, 97.5f);
        public const float BannerX = -883f;
        public const float NodeIconSize = 54f;

        /// <summary>The four stats' icon centres from the bar's centre, as the reference spaces them: ARD, Essence, CRP, Base DMG.</summary>
        public static readonly float[] StatIconX = { -662f, -351f, -104f, 169f };

        public const float StatIconSize = 46f;

        /// <summary>The Essence art is a small crystal in a wide empty margin, so it is drawn larger to stand as tall as the other icons.</summary>
        public const float EssenceIconSize = 110f;

        /// <summary>A stat's number starts this far right of its icon's centre and may run this wide.</summary>
        public const float StatTextOffset = 34f;
        public const float StatTextWidth = 190f;

        /// <summary>The two Charm slots' centres from the bar's centre; the Charm art carries its own frame.</summary>
        public static readonly float[] CharmSlotX = { 459f, 547f };

        public const float CharmIconSize = 62f;

        /// <summary>Where the Imprints run left to right, after the Charms to the bar's right end.</summary>
        public static readonly (float Left, float Right)[] ImprintStrips = { (690f, 950f) };

        public const float ImprintSize = 40f;
        public const float ImprintGap = 8f;

        private static readonly Color CharmPlaceholder = new Color(0.88f, 0.77f, 0.47f, 1f);
        private static readonly Color ImprintPlaceholder = new Color(0.6f, 0.75f, 0.9f, 1f);

        private readonly List<HeldIcon> _charmIcons = new List<HeldIcon>();
        private readonly List<HeldIcon> _imprintIcons = new List<HeldIcon>();
        private UnityEngine.UI.Text _essence = null!;
        private UnityEngine.UI.Text _ard = null!;
        private UnityEngine.UI.Text _crp = null!;
        private UnityEngine.UI.Text _baseDmg = null!;

        public RectTransform Rect { get; private set; } = null!;

        public Image Bar { get; private set; } = null!;

        /// <summary>The node banner at the bar's left; null while its art is owed.</summary>
        public Image? Banner { get; private set; }

        /// <summary>The encounter's node icon on the banner; null while the banner or that node type's icon is owed.</summary>
        public Image? NodeIcon { get; private set; }

        public IReadOnlyList<HeldIcon> CharmIcons => _charmIcons;

        public IReadOnlyList<HeldIcon> ImprintIcons => _imprintIcons;

        public string EssenceText => _essence.text;

        public string ArdText => _ard.text;

        public string CrpText => _crp.text;

        public string BaseDmgText => _baseDmg.text;

        public static TopBarView Build(BattleDriver driver, RectTransform parent, Vector2 position, HeldItems held)
        {
            if (driver == null)
            {
                throw new System.ArgumentNullException(nameof(driver));
            }

            held ??= HeldItems.None;
            var root = HudFactory.Rect("TopBar", parent, position, BarSize);
            var view = root.gameObject.AddComponent<TopBarView>();
            view.Rect = root;

            var barPiece = new LinePiece(UiKind, BarId, new Color(0.08f, 0.08f, 0.1f, 0.95f));
            view.Bar = HudFactory.StretchedImage("Bar", root, barPiece.Tint, barPiece.Sprite);

            view.DrawBanner(driver.Battle);

            view._ard = view.Stat("Ard", 0, ArdIconId, StatIconSize);
            view._essence = view.Stat("Essence", 1, EssenceIconId, EssenceIconSize);
            view._crp = view.Stat("Crp", 2, CrpIconId, StatIconSize);
            view._baseDmg = view.Stat("BaseDmg", 3, null, StatIconSize);

            view.DrawHeld(held);

            if (driver.Battle != null)
            {
                view.Refresh(driver.Battle);
            }

            driver.AttachPresenter(view);
            return view;
        }

        public void OnBattleEvent(Sim.Battle battle, BattleEvent battleEvent)
        {
            Refresh(battle);
        }

        /// <summary>Reads the four numbers from the run's stats as the battle holds them.</summary>
        public void Refresh(Sim.Battle battle)
        {
            var stats = battle.Stats;
            _essence.text = stats.Essence.ToString(CultureInfo.InvariantCulture);
            _ard.text = stats.Ard.ToString(CultureInfo.InvariantCulture) + "/" + stats.MaxArd.ToString(CultureInfo.InvariantCulture);
            _crp.text = stats.Crp.ToString(CultureInfo.InvariantCulture);
            _baseDmg.text = Strings.Format("map.base_dmg", stats.BaseDmg);
        }

        /// <summary>The node type whose icon a battle of a tier shows on the banner (PRD 3.3.9.1).</summary>
        public static NodeType NodeOf(EncounterTier tier)
        {
            switch (tier)
            {
                case EncounterTier.Elite: return NodeType.Elite;
                case EncounterTier.Boss: return NodeType.Boss;
                default: return NodeType.NormalBattle;
            }
        }

        /// <summary>
        /// The banner hangs from the top edge and runs a little below the bar; the node icon on
        /// it is the encounter tier's. Neither is drawn while its art is owed, so no placeholder
        /// block hangs off the bar.
        /// </summary>
        private void DrawBanner(Sim.Battle? battle)
        {
            var banner = new LinePiece(UiKind, BannerId, Color.white);
            if (!banner.Shipped)
            {
                return;
            }

            float y = BarSize.y / 2f - BannerSize.y / 2f;
            Banner = HudFactory.Image("Banner", Rect, banner.Tint, new Vector2(BannerX, y), BannerSize, banner.Sprite);
            if (battle == null)
            {
                return;
            }

            var node = new LinePiece(UiKind, NodeIconIdPrefix + NodeTypes.ToId(NodeOf(battle.Tier)), Color.white);
            if (node.Shipped)
            {
                NodeIcon = HudFactory.Image("Node", Banner.rectTransform, node.Tint, new Vector2(0f, 4f), new Vector2(NodeIconSize, NodeIconSize), node.Sprite);
            }
        }

        /// <summary>One stat: its icon where one ships, and its value to the icon's right; a stat with no icon starts where the icon would.</summary>
        private UnityEngine.UI.Text Stat(string name, int index, string? iconId, float iconSize)
        {
            float textLeft = StatIconX[index] - StatIconSize / 2f;
            if (iconId != null)
            {
                var icon = new LinePiece(UiKind, iconId, Color.white);
                if (icon.Shipped)
                {
                    HudFactory.Image(name + "Icon", Rect, icon.Tint, new Vector2(StatIconX[index], 0f), new Vector2(iconSize, iconSize), icon.Sprite);
                    textLeft = StatIconX[index] + StatTextOffset;
                }
            }

            var text = HudFactory.Text(name, Rect, 24, Color.white, TextAnchor.MiddleLeft, bold: true);
            text.rectTransform.anchoredPosition = new Vector2(textLeft + StatTextWidth / 2f, 0f);
            text.rectTransform.sizeDelta = new Vector2(StatTextWidth, 40f);
            return text;
        }

        /// <summary>
        /// The Charms into their slots in order, then the Imprints left to right, a stackable one
        /// held more than once shown once with its copy count. Tooltips name each one and its
        /// effect, as on the map (P9.5).
        /// </summary>
        private void DrawHeld(HeldItems held)
        {
            for (int i = 0; i < held.Charms.Count && i < CharmSlotX.Length; i++)
            {
                string id = held.Charms[i];
                var charm = held.Content?.FindCharm(id);
                _charmIcons.Add(HeldIcon.Create(Rect, HeldIcon.CharmKind, id, Tooltip(HeldIcon.CharmKind, id, charm?.Name ?? id), 1, new Vector2(CharmSlotX[i], 0f), CharmIconSize, CharmPlaceholder, tooltipRunsLeft: true));
            }

            var positions = ImprintPositions().GetEnumerator();
            foreach (var group in held.Imprints.GroupBy(id => id))
            {
                if (!positions.MoveNext())
                {
                    break;
                }

                var imprint = held.Content?.FindImprint(group.Key);
                _imprintIcons.Add(HeldIcon.Create(Rect, HeldIcon.ImprintKind, group.Key, Tooltip(HeldIcon.ImprintKind, group.Key, imprint?.Name ?? group.Key), group.Count(), new Vector2(positions.Current, 0f), ImprintSize, ImprintPlaceholder, tooltipRunsLeft: true));
            }
        }

        /// <summary>Every Imprint centre the bar offers, left to right.</summary>
        public static IEnumerable<float> ImprintPositions()
        {
            foreach (var strip in ImprintStrips)
            {
                for (float x = strip.Left + ImprintSize / 2f; x + ImprintSize / 2f <= strip.Right; x += ImprintSize + ImprintGap)
                {
                    yield return x;
                }
            }
        }

        private static string Tooltip(string kind, string id, string name)
        {
            return Strings.Format("map.held_tooltip", name, Strings.Get(kind + ".effect." + id));
        }
    }
}
