#nullable enable
using System;
using System.Collections.Generic;
using Chiki.Client.Audio;
using Chiki.Client.Driver;
using Chiki.Client.Keys;
using Chiki.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Chiki.Client.Presenter
{
    /// <summary>
    /// The sixteen slot widgets in two rows on the card plate (PRD 3.3.5.4, 3.3.2.2): both rows
    /// are always on screen, the active line's cards in the plate's eight large squares and the
    /// other line's as miniatures in the small squares under them. Each slot
    /// shows its Category's frame and icon (PRD 3.4.2), its key's label for the current layout
    /// (PRD 3.3.2.5), the card it holds, and while on cooldown a radial sweep with the beats
    /// left, read from the battle after every event.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SlotRowsView : MonoBehaviour, IBattlePresenter
    {
        /// <summary>The plate art's id; it bakes the four key-pair groups, their Category icons, a large and a small square per key and the key squares.</summary>
        public const string PanelId = "card-panel";

        /// <summary>The plate art, 3672 by 810, drawn at 0.375 of its pixel size like the rest of the battle art.</summary>
        public const float ArtScale = 0.375f;
        public static readonly Vector2 PanelSize = new Vector2(3672f * ArtScale, 810f * ArtScale);

        /// <summary>
        /// The active line's card centres from the plate's centre, Q to P: the centres of the
        /// eight large squares measured in the plate art (239.5, 677.5, 1157.5, 1595.5, 2075.5,
        /// 2513.5, 2993.5 and 3430.5 px from its left edge, 306.5 px down). The art is not evenly spaced.
        /// </summary>
        public static readonly float[] CardX = { -598.69f, -434.44f, -254.44f, -90.19f, 89.81f, 254.06f, 434.06f, 597.94f };
        public const float CardY = 36.94f;

        /// <summary>
        /// The centres of the small squares under each large one (232, 671, 1152, 1591, 2071,
        /// 2510, 2991 and 3430 px from the art's left edge): the upper one, 610 px down, holds the
        /// inactive line's card and the lower one, 739 px down on the plate's bottom edge, the key letter.
        /// </summary>
        public static readonly float[] SmallX = { -601.5f, -436.88f, -256.5f, -91.88f, 88.13f, 252.75f, 433.13f, 597.75f };
        public const float InactiveY = -76.88f;
        public const float KeyY = -125.25f;

        /// <summary>The inactive line's card, inside the 40 px its small square leaves it.</summary>
        public const float InactiveCardSize = 38f;

        /// <summary>The inactive line's cards as a fraction of the active line's (PRD 3.3.5.4).</summary>
        public const float InactiveScale = InactiveCardSize / SlotWidget.CardSize;

        public const float DefaultRowWidth = 3672f * ArtScale;
        public const float DefaultRowHeight = 810f * ArtScale;

        private readonly RectTransform[] _rows = new RectTransform[Slot.LineCount];
        private readonly List<SlotWidget> _widgets = new List<SlotWidget>();
        private readonly Dictionary<Slot, SlotWidget> _bySlot = new Dictionary<Slot, SlotWidget>();
        private BeatClock? _clock;
        private BeatCursor? _cursor;
        private Sim.Battle? _battle;
        private BattleInput? _input;
        private Func<Slot, CardDefinition?>? _cardInSlot;

        /// <summary>The active line, 0 or 1 (PRD 3.3.2.2).</summary>
        public int ActiveLine { get; private set; }

        public IReadOnlyList<RectTransform> Rows => _rows;

        /// <summary>The panel art behind the cards.</summary>
        public Image Panel { get; private set; } = null!;

        public IReadOnlyList<SlotWidget> Widgets => _widgets;

        public static SlotRowsView Build(BattleDriver driver, RectTransform parent, Vector2 anchoredPosition, Func<Slot, CardDefinition?>? cardInSlot, BattleInput? input)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var root = HudFactory.Rect("SlotRows", parent, anchoredPosition, PanelSize);
            var view = root.gameObject.AddComponent<SlotRowsView>();
            view.Init(driver, root, cardInSlot, input);
            driver.AttachPresenter(view);
            return view;
        }

        public SlotWidget Widget(Slot slot)
        {
            if (slot is null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            return _bySlot[slot];
        }

        /// <summary>The width a line's row is rendered at.</summary>
        public float RowWidth(int line)
        {
            return _rows[line].sizeDelta.x;
        }

        /// <summary>Makes a line the active one and re-lays both rows out (PRD 3.3.2.2).</summary>
        public void SetActiveLine(int line)
        {
            if (line < 0 || line >= Slot.LineCount)
            {
                throw new ArgumentOutOfRangeException(nameof(line), "Line must be 0 or 1.");
            }

            ActiveLine = line;
            Layout();
        }

        public void SetGlow(Slot slot, bool on)
        {
            Widget(slot).SetGlow(on);
        }

        /// <summary>Flashes a slot's key at an audio time (PRD 3.3.8.1).</summary>
        public void Flash(Slot slot, int audioTimeMs)
        {
            Widget(slot).Flash(audioTimeMs);
        }

        /// <summary>Flashes a slot as refused at an audio time; no press flash shows (PRD 3.3.5.3).</summary>
        public void FlashDisabled(Slot slot, int audioTimeMs)
        {
            Widget(slot).FlashDisabled(audioTimeMs);
        }

        /// <summary>
        /// Moves every widget's flashes and cooldown sweep to an audio time, as the frame loop
        /// does; the tests drive it at an exact time rather than at whatever the frame landed on.
        /// </summary>
        public void TickAt(int audioTimeMs)
        {
            if (_battle == null)
            {
                return;
            }

            _cursor ??= new BeatCursor(_battle.BeatMap);
            float beatMs = HudFactory.BeatMs(_battle);
            float beatNow = _cursor.BeatAt(audioTimeMs);
            foreach (var widget in _widgets)
            {
                widget.Tick(audioTimeMs, beatMs, beatNow);
            }
        }

        /// <summary>Re-reads every key's label from the current keyboard layout (PRD 3.3.2.5).</summary>
        public void RefreshLabels()
        {
            var keyboard = Keyboard.current;
            foreach (var widget in _widgets)
            {
                widget.SetKeyLabel(keyboard != null ? InputMap.Label(widget.Slot.Key, keyboard) : InputMap.PhysicalKey(widget.Slot.Key).ToString());
            }
        }

        public void OnBattleEvent(Sim.Battle battle, BattleEvent battleEvent)
        {
            _battle = battle;
            Refresh(battle);
        }

        /// <summary>Reads every slot's card and cooldown from the battle (PRD 3.3.5.4).</summary>
        public void Refresh(Sim.Battle battle)
        {
            foreach (var widget in _widgets)
            {
                widget.SetCooldown(battle.CooldownOf(widget.Slot));
                var card = _cardInSlot?.Invoke(widget.Slot);
                widget.SetCard(card);
            }
        }

        private void Init(BattleDriver driver, RectTransform root, Func<Slot, CardDefinition?>? cardInSlot, BattleInput? input)
        {
            _clock = driver.Clock;
            _battle = driver.Battle;
            _cardInSlot = cardInSlot;
            _input = input;

            // The panel first, so every row draws over it.
            var panelPiece = new LinePiece(SlotWidget.UiKind, PanelId, new Color(0.1f, 0.1f, 0.12f, 0.9f));
            Panel = HudFactory.StretchedImage("Panel", root, panelPiece.Tint, panelPiece.Sprite);

            for (int line = 0; line < Slot.LineCount; line++)
            {
                _rows[line] = HudFactory.Rect("Line" + (line + 1), root, Vector2.zero, PanelSize);
            }

            foreach (var slot in Slot.All)
            {
                var widget = new SlotWidget(slot, _rows[slot.Line]);
                _widgets.Add(widget);
                _bySlot[slot] = widget;
            }

            RefreshLabels();
            if (input != null)
            {
                ActiveLine = input.ActiveLine;
                input.LineSwitched += SetActiveLine;
            }

            Layout();
            if (_battle != null)
            {
                Refresh(_battle);
            }
        }

        /// <summary>
        /// Both lines share the one plate and both are always shown (PRD 3.3.2.2, 3.3.5.4): the
        /// active line's eight cards lie in the large squares with their key letters in the
        /// squares on the plate's bottom edge, and the inactive line's lie as miniatures in the
        /// small squares between. Switching lines swaps the two. The inactive row keeps the
        /// compact size so <see cref="RowWidth"/> still tells the lines apart.
        /// </summary>
        private void Layout()
        {
            int perLine = _widgets.Count / Slot.LineCount;
            for (int line = 0; line < Slot.LineCount; line++)
            {
                bool active = line == ActiveLine;
                float scale = active ? 1f : InactiveScale;
                var row = _rows[line];
                row.sizeDelta = PanelSize * scale;
                for (int i = 0; i < perLine; i++)
                {
                    var widget = _widgets[line * perLine + i];
                    widget.SetCompact(!active, scale);
                    widget.Rect.anchoredPosition = active ? new Vector2(CardX[i], CardY) : new Vector2(SmallX[i], InactiveY);
                    widget.SetKeyLabelOffset(new Vector2(SmallX[i] - CardX[i], KeyY - CardY));
                }
            }
        }

        private void LateUpdate()
        {
            if (_clock == null || !_clock.IsScheduled || _battle == null)
            {
                return;
            }

            TickAt(Math.Max(0, _clock.NowMs));
        }

        private void OnDestroy()
        {
            if (_input != null)
            {
                _input.LineSwitched -= SetActiveLine;
            }
        }
    }
}
