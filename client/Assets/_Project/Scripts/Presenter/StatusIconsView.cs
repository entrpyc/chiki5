#nullable enable
using System;
using System.Collections.Generic;
using Chiki.Client.Driver;
using Chiki.Client.Text;
using Chiki.Client.Visuals;
using Chiki.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Chiki.Client.Presenter
{
    /// <summary>
    /// One side's bar, the enemy's HP or the player's ARD (PRD 3.3.7.1), as the battle art draws
    /// it: a tall frame in the bottom-left corner with a gem at its foot, blue for the player and
    /// red for the enemy, filling from the bottom. While the side holds Block (PRD 3.3.4.2) the
    /// fill turns to the art's Block colour and the Block value is written on the bar. Each
    /// status kind on that side is one icon with its total stacks and the longest time left, in
    /// a column beside the bar on its outer side; a status that lasts until consumed shows no
    /// countdown.
    /// </summary>
    public sealed class SideBarView
    {
        /// <summary>The bar art, 80 by 680, drawn at 0.375 of its pixel size like the rest of the battle art.</summary>
        public const float ArtScale = 0.375f;
        public const float BarWidth = 80f * ArtScale;
        public const float BarHeight = 680f * ArtScale;

        public const float IconSize = 44f;
        public const float IconGap = 6f;

        /// <summary>The kind a standing ability's badge is catalogued under (P2.4).</summary>
        public const string AbilityKind = "ability";

        /// <summary>The kind the bar frames and fills are catalogued under (P4.4).</summary>
        public const string UiKind = "ui";

        public const string PlayerFrameId = "bar-player";
        public const string EnemyFrameId = "bar-enemy";
        public const string FillId = "bar-fill";
        public const string PlayerBlockFillId = "bar-player-block";
        public const string EnemyBlockFillId = "bar-enemy-block";

        /// <summary>
        /// The part of the bar art the fill shows through, in its own pixel rows from the top:
        /// the fill's first row and the frame's border above the gem.
        /// </summary>
        public const float InteriorTopPx = 15f;
        public const float InteriorBottomPx = 603f;
        public const float ArtHeightPx = 680f;

        private static readonly Color BarBackground = new Color(0.12f, 0.12f, 0.15f, 1f);
        private static readonly Color HealthTint = new Color(0.8f, 0.2f, 0.25f, 1f);
        private static readonly Color BlockTint = new Color(0.16f, 0.71f, 0.82f, 1f);

        private readonly Image _frame;
        private readonly Image _fill;
        private readonly Image _ability;
        private readonly UnityEngine.UI.Text _blockValue;
        private readonly UnityEngine.UI.Text _label;
        private readonly LinePiece _healthPiece;
        private readonly LinePiece _blockPiece;
        private readonly List<StatusIconWidget> _pool = new List<StatusIconWidget>();
        private readonly List<StatusIconWidget> _shown = new List<StatusIconWidget>();
        private bool _blocked;

        public StatusTarget Side { get; }

        public RectTransform Root { get; }

        public RectTransform Bar { get; }

        /// <summary>The column the icons sit in, beside the bar: left of the player's, right of the enemy's.</summary>
        public RectTransform IconsRow { get; }

        /// <summary>The icons on screen, one per status kind on this side, in kind order.</summary>
        public IReadOnlyList<StatusIconWidget> Icons => _shown;

        /// <summary>The badge of a standing ability on this side, Iron Veil among them (PRD 3.6.9); hidden while none stands.</summary>
        public Image AbilityBadge => _ability;

        /// <summary>The frame the bar is drawn in (P4.4).</summary>
        public Image Frame => _frame;

        /// <summary>The bar's fill, a vertically filled image rising from the gem (P4.4).</summary>
        public Image FillImage => _fill;

        /// <summary>How full the bar is, 0 at empty and 1 at full (P4.4).</summary>
        public float Fill { get; private set; } = 1f;

        /// <summary>The Block value written on the bar; empty while the side holds no Block.</summary>
        public string BlockText => _blockValue.text;

        /// <summary>Whether the bar shows the side's Block: its fill in the Block colour and the value on it.</summary>
        public bool BlockShown => _blocked;

        /// <summary>The content id the badge shows, or null while no ability stands.</summary>
        public string? AbilityShown { get; private set; }

        /// <summary>The bar's value as text; kept for the tests, not drawn, since the bar art leaves it no room.</summary>
        public string LabelText => _label.text;

        internal SideBarView(StatusTarget side, RectTransform parent, Vector2 anchoredPosition)
        {
            Side = side;
            bool enemy = side == StatusTarget.Enemy;
            Root = HudFactory.Rect(side + "Bar", parent, anchoredPosition, new Vector2(BarWidth, BarHeight));

            var framePiece = new LinePiece(UiKind, enemy ? EnemyFrameId : PlayerFrameId, BarBackground);
            _frame = HudFactory.Image("Bar", Root, framePiece.Tint, Vector2.zero, new Vector2(BarWidth, BarHeight), framePiece.Sprite);
            Bar = _frame.rectTransform;

            // The fill art runs on behind the gem, so it is clipped to the bar's interior; inside
            // the clip it keeps the bar's own rect, which is what lines it up with the frame.
            float bottomInset = (ArtHeightPx - InteriorBottomPx) * ArtScale;
            float topInset = InteriorTopPx * ArtScale;
            var interior = HudFactory.Stretch(HudFactory.Rect("Interior", Bar));
            interior.offsetMin = new Vector2(0f, bottomInset);
            interior.offsetMax = new Vector2(0f, -topInset);
            interior.gameObject.AddComponent<RectMask2D>();

            _healthPiece = new LinePiece(UiKind, FillId, HealthTint);
            _blockPiece = new LinePiece(UiKind, enemy ? EnemyBlockFillId : PlayerBlockFillId, BlockTint);
            _fill = HudFactory.StretchedImage("Fill", interior, _healthPiece.Tint, _healthPiece.Sprite);
            _fill.rectTransform.offsetMin = new Vector2(0f, -bottomInset);
            _fill.rectTransform.offsetMax = new Vector2(0f, topInset);
            _fill.type = UnityEngine.UI.Image.Type.Filled;
            _fill.fillMethod = UnityEngine.UI.Image.FillMethod.Vertical;
            _fill.fillOrigin = (int)UnityEngine.UI.Image.OriginVertical.Bottom;
            ApplyFill();

            _label = HudFactory.StretchedText("Label", Bar, 18, Color.white, TextAnchor.MiddleCenter);
            _label.gameObject.SetActive(false);

            _blockValue = HudFactory.Text("BlockValue", Bar, 16, Color.white, TextAnchor.MiddleCenter, bold: true);
            _blockValue.rectTransform.anchoredPosition = new Vector2(0f, (bottomInset - topInset) / 2f);
            _blockValue.rectTransform.sizeDelta = new Vector2(BarWidth, 24f);
            _blockValue.gameObject.SetActive(false);

            // The statuses run down a column on the bar's outer side, so neither column crosses the other bar.
            float columnX = (BarWidth / 2f + IconGap + IconSize / 2f) * (enemy ? 1f : -1f);
            IconsRow = HudFactory.Rect("Statuses", Root, new Vector2(columnX, 0f), new Vector2(IconSize, BarHeight));

            _ability = HudFactory.Image("Ability", IconsRow, Color.white, Vector2.zero, new Vector2(IconSize, IconSize));
            _ability.gameObject.SetActive(false);
        }

        /// <summary>Shows a standing ability's badge at the head of this side's icon column, or hides it when the id is null (P2.4).</summary>
        public void ShowAbility(string? abilityId)
        {
            if (AbilityShown != abilityId)
            {
                AbilityShown = abilityId;
                if (abilityId != null)
                {
                    HudFactory.SetSprite(_ability, VisualCatalogue.Active.Sprite(AbilityKind, abilityId));
                }
            }

            bool shown = abilityId != null;
            if (_ability.gameObject.activeSelf != shown)
            {
                _ability.gameObject.SetActive(shown);
            }

            LayoutRow();
        }

        public void SetBar(int value, int max, string text)
        {
            Fill = max > 0 ? Mathf.Clamp01(value / (float)max) : 0f;
            _label.text = text;
            ApplyFill();
        }

        /// <summary>Shows this side's Block on the bar, its fill in the Block colour and the value written on it, or clears both at zero (P4.4).</summary>
        public void SetBlock(int block)
        {
            _blocked = block > 0;
            _blockValue.text = _blocked ? Strings.Format("bar.block", block) : string.Empty;
            if (_blockValue.gameObject.activeSelf != _blocked)
            {
                _blockValue.gameObject.SetActive(_blocked);
            }

            ApplyFill();
        }

        /// <summary>
        /// Draws the fill for the bar's fraction in the health or the Block art. The image is the
        /// whole bar art tall, so the fraction is mapped onto the rows its interior covers.
        /// </summary>
        private void ApplyFill()
        {
            var piece = _blocked ? _blockPiece : _healthPiece;
            if (_fill.sprite != piece.Sprite)
            {
                _fill.sprite = piece.Sprite;
            }

            _fill.color = piece.Tint;
            float empty = (ArtHeightPx - InteriorBottomPx) / ArtHeightPx;
            float full = (ArtHeightPx - InteriorTopPx) / ArtHeightPx;
            _fill.fillAmount = Mathf.Lerp(empty, full, Fill);
        }

        /// <summary>Shows one icon per status kind on the side: total stacks and the longest time left (PRD 3.3.7.1).</summary>
        public void SetStatuses(StatusSet statuses)
        {
            if (statuses is null)
            {
                throw new ArgumentNullException(nameof(statuses));
            }

            _shown.Clear();
            int next = 0;
            foreach (StatusKind kind in Enum.GetValues(typeof(StatusKind)))
            {
                if (!statuses.Has(kind))
                {
                    continue;
                }

                int? remaining = LongestRemaining(statuses, kind);
                if (next >= _pool.Count)
                {
                    _pool.Add(StatusIconWidget.Create(IconsRow, IconSize));
                }

                var icon = _pool[next];
                icon.Set(kind, statuses.Stacks(kind), remaining);
                if (!icon.gameObject.activeSelf)
                {
                    icon.gameObject.SetActive(true);
                }

                _shown.Add(icon);
                next++;
            }

            for (int i = next; i < _pool.Count; i++)
            {
                if (_pool[i].gameObject.activeSelf)
                {
                    _pool[i].HideTooltip();
                    _pool[i].gameObject.SetActive(false);
                }
            }

            LayoutRow();
        }

        /// <summary>
        /// Lays the column out as one sequence from the bar's top downwards: a standing ability's
        /// badge, then one icon per status.
        /// </summary>
        private void LayoutRow()
        {
            int n = 0;
            float Next() => BarHeight / 2f - IconSize / 2f - n++ * (IconSize + IconGap);
            if (_ability.gameObject.activeSelf)
            {
                _ability.rectTransform.anchoredPosition = new Vector2(0f, Next());
            }

            foreach (var icon in _shown)
            {
                icon.Rect.anchoredPosition = new Vector2(0f, Next());
            }
        }

        private static int? LongestRemaining(StatusSet statuses, StatusKind kind)
        {
            int? longest = null;
            foreach (var instance in statuses.Instances)
            {
                if (instance.Kind == kind && instance.RemainingBeats.HasValue)
                {
                    longest = longest.HasValue ? Math.Max(longest.Value, instance.RemainingBeats.Value) : instance.RemainingBeats.Value;
                }
            }

            return longest;
        }
    }

    /// <summary>
    /// The two bars and their status icons (PRD 3.3.7.1): the enemy's HP with its Block and
    /// statuses, the player's ARD with Block and statuses, each refreshed from the battle's state
    /// after every event.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StatusIconsView : MonoBehaviour, IBattlePresenter
    {
        private int? _veilModifierId;

        public SideBarView Player { get; private set; } = null!;

        public SideBarView Enemy { get; private set; } = null!;

        public static StatusIconsView Build(BattleDriver driver, RectTransform parent, Vector2 enemyPosition, Vector2 playerPosition)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var root = HudFactory.Rect("Bars", parent);
            var view = root.gameObject.AddComponent<StatusIconsView>();
            view.Enemy = new SideBarView(StatusTarget.Enemy, root, enemyPosition);
            view.Player = new SideBarView(StatusTarget.Player, root, playerPosition);
            if (driver.Battle != null)
            {
                view.Refresh(driver.Battle);
            }

            driver.AttachPresenter(view);
            return view;
        }

        public SideBarView Side(StatusTarget target)
        {
            return target == StatusTarget.Enemy ? Enemy : Player;
        }

        /// <summary>
        /// Refreshes both bars after every event, and follows the stream for the modifiers that
        /// veil the enemy (PRD 3.6.9): the ability's badge joins the enemy's icons while one
        /// stands and leaves when that same modifier expires.
        /// </summary>
        public void OnBattleEvent(Sim.Battle battle, BattleEvent battleEvent)
        {
            if (battleEvent is ModifierActivated activated && EnemyVeil.Veils(activated))
            {
                _veilModifierId = activated.ModifierId;
                Enemy.ShowAbility(EnemyVeil.AbilityId(battle));
            }
            else if (battleEvent is ModifierExpired expired && _veilModifierId == expired.ModifierId)
            {
                _veilModifierId = null;
                Enemy.ShowAbility(null);
            }

            Refresh(battle);
        }

        public void Refresh(Sim.Battle battle)
        {
            Enemy.SetBar(battle.EnemyHp, battle.EnemyMaxHp, Strings.Format("bar.enemy_hp", battle.EnemyHp, battle.EnemyMaxHp));
            Enemy.SetBlock(battle.EnemyBlock);
            Enemy.SetStatuses(battle.EnemyStatuses);
            Player.SetBar(battle.Stats.Ard, battle.Stats.MaxArd, Strings.Format("bar.ard", battle.Stats.Ard, battle.Stats.MaxArd));
            Player.SetBlock(battle.Block);
            Player.SetStatuses(battle.PlayerStatuses);
        }
    }
}
