#nullable enable
using System;
using Chiki.Client.Driver;
using Chiki.Client.Keys;
using Chiki.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Chiki.Client.Presenter
{
    /// <summary>
    /// The minimal combat presenter (Phase 14): a world-space canvas holding the top bar, the
    /// Rhythm Line, both slot rows on the card plate, the Signature Chain, the two bars with
    /// their status icons, and the judgment feedback, every
    /// one attached to the driver's event stream. Built in code until the prefabs and visual
    /// catalogues carry art; the layout is a 1920 by 1080 canvas at 100 pixels per unit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleHud : MonoBehaviour
    {
        public const float CanvasWidth = 1920f;
        public const float CanvasHeight = 1080f;
        public const float PixelsPerUnit = 100f;

        // Every point below is measured in the artist's 2560 by 1440 battle reference and
        // brought to the canvas at three quarters, from its centre with y up.

        /// <summary>Over the enemy on the stage.</summary>
        public static readonly Vector2 EnemyPoint = new Vector2(14f, 60f);

        /// <summary>Over the player on the stage, where a heavy hit bursts (P4.2).</summary>
        public static readonly Vector2 PlayerPoint = new Vector2(-186f, 45f);

        /// <summary>The top bar, flush with the top edge.</summary>
        public static readonly Vector2 TopBarPoint = new Vector2(0f, 498.75f);

        /// <summary>The player's ARD bar, standing in the bottom-left corner; its statuses run down its left side.</summary>
        public static readonly Vector2 PlayerBarPoint = new Vector2(-852.75f, -377.25f);

        /// <summary>The enemy's HP bar, standing beside the player's; its statuses run down its right side.</summary>
        public static readonly Vector2 EnemyBarPoint = new Vector2(-792.75f, -377.25f);

        /// <summary>The Rhythm Line, between the stage and the card plate, from 118 to 2222 px across the reference.</summary>
        public static readonly Vector2 RhythmLinePoint = new Vector2(-82.5f, -176.25f);
        public static readonly Vector2 RhythmLineSize = new Vector2(1578f, 110f);

        /// <summary>The card plate, centred along the bottom edge.</summary>
        public static readonly Vector2 SlotRowsPoint = new Vector2(0f, -378.4f);

        /// <summary>The Signature Chain, standing right of the card plate.</summary>
        public static readonly Vector2 SignatureChainPoint = new Vector2(822.4f, -377.25f);

        public Canvas Canvas { get; private set; } = null!;

        /// <summary>The arena and the two fighters, behind everything the canvas draws (P5.1 to P5.3).</summary>
        public StageView Stage { get; private set; } = null!;

        public RhythmLineView RhythmLine { get; private set; } = null!;

        public SlotRowsView Slots { get; private set; } = null!;

        public StatusIconsView Statuses { get; private set; } = null!;

        /// <summary>The three boxes of banked cards beside the card plate (PRD 3.3.6.1).</summary>
        public SignatureChainView SignatureChain { get; private set; } = null!;

        public JudgmentCues Cues { get; private set; } = null!;

        public FeedbackPresenter Feedback { get; private set; } = null!;

        /// <summary>The CRP readout (PRD 3.8.1).</summary>
        public CrpView Crp { get; private set; } = null!;

        /// <summary>The bar along the top: Charms, Imprints and the run's numbers.</summary>
        public TopBarView TopBar { get; private set; } = null!;

        /// <summary>The shake on the battle camera; null when the HUD was built without a camera.</summary>
        public CameraShake? Shake { get; private set; }

        /// <summary>The burst a heavy hit plays over the player (P4.2).</summary>
        public HitEffectView HitEffect { get; private set; } = null!;

        public static BattleHud Build(BattleDriver driver, Camera? camera, BattleInput? input, Func<Slot, CardDefinition?>? cardInSlot, HeldItems? held = null)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var root = new GameObject("BattleHud", typeof(RectTransform));
            var hud = root.AddComponent<BattleHud>();
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            root.AddComponent<GraphicRaycaster>();
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            rect.localScale = Vector3.one / PixelsPerUnit;
            rect.position = Vector3.zero;
            hud.Canvas = canvas;

            // The stage is world geometry, not canvas geometry: it stands beside the HUD rather
            // than inside it, because the canvas is scaled to pixels and sprites are not. The HUD
            // still owns it, and takes it down with itself.
            hud.Stage = StageView.Build(driver);

            hud.RhythmLine = RhythmLineView.Build(driver, rect, RhythmLinePoint, RhythmLineSize);
            hud.TopBar = TopBarView.Build(driver, rect, TopBarPoint, held ?? HeldItems.None);
            hud.Slots = SlotRowsView.Build(driver, rect, SlotRowsPoint, cardInSlot, input);
            hud.SignatureChain = SignatureChainView.Build(driver, rect, SignatureChainPoint, cardInSlot);
            // After the plate, so a status tooltip opens over it rather than under it.
            hud.Statuses = StatusIconsView.Build(driver, rect, EnemyBarPoint, PlayerBarPoint);
            hud.HitEffect = HitEffectView.Build(rect, PlayerPoint, driver.Clock);
            // CRP stays tracked for the run and the tests, but is not shown in battle (operator layout, 2026-10-23).
            hud.Crp = CrpView.Build(driver, rect, new Vector2(0f, 500f));
            hud.Crp.gameObject.SetActive(false);

            if (camera != null)
            {
                hud.Shake = camera.GetComponent<CameraShake>();
                if (hud.Shake == null)
                {
                    hud.Shake = camera.gameObject.AddComponent<CameraShake>();
                }

                hud.Shake.Clock = driver.Clock;
            }

            hud.Cues = root.AddComponent<JudgmentCues>();
            hud.Feedback = FeedbackPresenter.Build(driver, root, hud.Cues, hud.Slots, hud.Shake, cardInSlot, hud.HitEffect);
            return hud;
        }

        private void OnDestroy()
        {
            if (Stage != null)
            {
                Destroy(Stage.gameObject);
            }
        }
    }
}
