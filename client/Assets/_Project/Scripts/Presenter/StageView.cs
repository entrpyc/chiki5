#nullable enable
using System;
using Chiki.Client.Audio;
using Chiki.Client.Driver;
using Chiki.Client.Visuals;
using Chiki.Sim;
using UnityEngine;

namespace Chiki.Client.Presenter
{
    /// <summary>
    /// The stage the battle is fought on (PRD 3.14.1, P5.1 to P5.3): the arena behind everything
    /// with its clouds and fireflies, the enemy standing on the right facing left and the player
    /// on the left facing right, both on the stone at the arena's floor line and both behind the
    /// HUD. Every position is measured in the artist's 2560 by 1440 battle reference.
    ///
    /// The enemy is driven by the chart, not by the stream: every render looks at the actions
    /// still to come and starts each one's clip early enough that its strike frame lands on the
    /// action's beat, with a Charge's wind-up loop covering the beats between its telegraph and
    /// its landing (PRD 3.6.16). The stream drives only what the chart cannot know — a hit, a
    /// press and a death. Nothing here reads <c>Time.time</c>: every clip is placed and stepped
    /// from the beat map.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageView : MonoBehaviour, IBattlePresenter
    {
        /// <summary>The arena's kind and id in the visual catalogue (P5.3).</summary>
        public const string BackgroundKind = "bg";
        public const string BackgroundId = "arena";

        /// <summary>The kinds the two fighters' clips are catalogued under.</summary>
        public const string PlayerKind = "player";
        public const string EnemyKind = "enemy";

        /// <summary>The drifting cloud band and the firefly of the arena, catalogued with it.</summary>
        public const string CloudsId = "clouds";
        public const string FireflyId = "firefly";

        /// <summary>The player character on the stage, as the battle art names her (operator art, 2026-12-11).</summary>
        public const string PlayerSubject = "aika";

        /// <summary>
        /// The enemy drawn for any enemy whose own art has not shipped (operator choice,
        /// 2026-12-11), so the stage is never missing its second fighter. An enemy switches to
        /// its own clips the moment its idle is catalogued.
        /// </summary>
        public const string StandInEnemySubject = "rak";

        /// <summary>
        /// The battle art is composed on a 2560 by 1440 frame (the artist's battle reference),
        /// which the 1080p stage shows whole: one reference pixel is this many world units.
        /// </summary>
        public const float ReferenceUnit = BattleHud.CanvasHeight / 1440f / BattleHud.PixelsPerUnit;

        /// <summary>The height of the frame the camera shows, in world units.</summary>
        public const float FrameHeight = BattleHud.CanvasHeight / BattleHud.PixelsPerUnit;

        /// <summary>The floor line in world units: the fighters' feet stand 818 px down the reference frame, on the stone.</summary>
        public const float FloorY = (720f - 818f) * ReferenceUnit;

        /// <summary>Where each fighter stands, measured in the reference: the player left of centre, the enemy just right of it.</summary>
        public const float PlayerStandX = (1030.5f - 1280f) * ReferenceUnit;
        public const float EnemyStandX = (1301f - 1280f) * ReferenceUnit;

        /// <summary>The sorting orders that put the arena behind its clouds and fireflies, those behind the fighters and all of it behind the HUD.</summary>
        public const int BackgroundOrder = -200;
        public const int CloudsOrder = -190;
        public const int FireflyOrder = -180;
        public const int FighterOrder = -100;

        /// <summary>The cloud band is drawn at twice the reference's size; its top edge sits 300 px down the frame.</summary>
        public const float CloudsScale = 0.5f * ReferenceUnit * BattleHud.PixelsPerUnit;
        public const float CloudsTopY = (720f - 300f) * ReferenceUnit;

        /// <summary>World units the clouds drift left in one second of audio time.</summary>
        public const float CloudsDriftPerSecond = 0.12f;

        /// <summary>The open sky between the trees, in reference pixels (left, top, right, bottom): the clouds show only inside it.</summary>
        private static readonly Vector4 SkyWindow = new Vector4(700f, 300f, 2000f, 580f);

        /// <summary>Where the fireflies hang, in reference pixels, as the battle reference places them.</summary>
        private static readonly Vector2[] FireflyPoints =
        {
            new Vector2(310f, 535f), new Vector2(505f, 632f), new Vector2(767f, 612f), new Vector2(795f, 618f),
            new Vector2(2021f, 638f), new Vector2(2273f, 716f), new Vector2(2433f, 636f), new Vector2(2452f, 611f),
        };

        /// <summary>One slow pulse of a firefly, in milliseconds of audio time.</summary>
        public const int FireflyPulseMs = 4000;

        /// <summary>How far ahead the stage looks for actions to start a clip for.</summary>
        public const int HorizonBeats = 4;

        private BattleDriver? _driver;
        private Sim.Battle? _battle;
        private int _nextActionIndex;
        private int _windingUpIndex = -1;
        private Transform? _clouds;
        private float _cloudsSpan;
        private readonly System.Collections.Generic.List<SpriteRenderer> _fireflies = new System.Collections.Generic.List<SpriteRenderer>();

        public SpriteRenderer Background { get; private set; } = null!;

        /// <summary>The fireflies hanging over the arena; empty while their art is owed.</summary>
        public System.Collections.Generic.IReadOnlyList<SpriteRenderer> Fireflies => _fireflies;

        /// <summary>A point of the 2560 by 1440 battle reference, in world units.</summary>
        public static Vector2 ReferencePoint(float x, float y)
        {
            return new Vector2((x - 1280f) * ReferenceUnit, (720f - y) * ReferenceUnit);
        }

        public FighterView Enemy { get; private set; } = null!;

        public FighterView Player { get; private set; } = null!;

        /// <summary>The audio time of the last render.</summary>
        public int RenderedAtMs { get; private set; }

        public bool HasRendered { get; private set; }

        /// <summary>The subject a content id names: the id without its kind prefix, as the sprite conventions spell it.</summary>
        public static string SubjectOf(string kind, string contentId)
        {
            if (string.IsNullOrEmpty(contentId))
            {
                return "";
            }

            string prefix = kind + "-";
            return contentId.StartsWith(prefix, StringComparison.Ordinal) ? contentId.Substring(prefix.Length) : contentId;
        }

        /// <summary>Builds the stage under the battle's transform and attaches it to the driver's stream.</summary>
        public static StageView Build(BattleDriver driver, Transform? parent = null)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var root = new GameObject("Stage");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            var stage = root.AddComponent<StageView>();
            stage._driver = driver;
            stage._battle = driver.Battle;

            var backdrop = new GameObject("Arena");
            backdrop.transform.SetParent(root.transform, false);
            stage.Background = backdrop.AddComponent<SpriteRenderer>();
            bool arenaShipped = VisualCatalogue.Active.Has(BackgroundKind, BackgroundId);
            stage.Background.sprite = VisualCatalogue.Active.Sprite(BackgroundKind, BackgroundId);
            stage.Background.sortingOrder = BackgroundOrder;
            if (arenaShipped && stage.Background.sprite.bounds.size.y > 0f)
            {
                // The arena is the whole reference frame, so it is drawn at the height of the camera's.
                float fit = FrameHeight / stage.Background.sprite.bounds.size.y;
                backdrop.transform.localScale = new Vector3(fit, fit, 1f);
            }

            stage.BuildAmbience(root.transform);

            var clock = driver.Clock;
            var map = stage._battle?.BeatMap;
            string enemySubject = SubjectOf(EnemyKind, stage._battle?.Enemy.Id ?? "");
            var visuals = VisualCatalogue.Active;
            if (!visuals.HasClip(EnemyKind, enemySubject + "-" + FighterClips.Idle)
                && visuals.HasClip(EnemyKind, StandInEnemySubject + "-" + FighterClips.Idle))
            {
                enemySubject = StandInEnemySubject;
            }

            stage.Enemy = FighterView.Build(root.transform, "Enemy", EnemyKind, enemySubject, new Vector2(EnemyStandX, FloorY), true, clock, map, FighterOrder);
            stage.Player = FighterView.Build(root.transform, "Player", PlayerKind, PlayerSubject, new Vector2(PlayerStandX, FloorY), false, clock, map, FighterOrder);

            driver.AttachPresenter(stage);
            if (stage._battle != null)
            {
                stage.Render(Math.Max(0, stage._battle.CurrentTimeMs));
            }

            return stage;
        }

        /// <summary>
        /// Whether the arena covers everything a camera frames. The background is wider than the
        /// 16:9 frame so an ultrawide window shows more of its sides and never the clear colour
        /// (P5.3).
        /// </summary>
        public bool Covers(Camera camera)
        {
            if (camera == null || Background.sprite == null)
            {
                return false;
            }

            const float slack = 0.001f;
            var bounds = Background.bounds;
            var eye = camera.transform.position;
            float halfHeight = camera.orthographicSize;
            float halfWidth = halfHeight * camera.aspect;
            return bounds.min.x <= eye.x - halfWidth + slack
                && bounds.max.x >= eye.x + halfWidth - slack
                && bounds.min.y <= eye.y - halfHeight + slack
                && bounds.max.y >= eye.y + halfHeight - slack;
        }

        /// <summary>
        /// Follows the stream for what the chart cannot know: damage either way is a hit, a
        /// judged press is the player's answer to the action it was graded against, and the end
        /// of the battle lays the loser down on a held last frame.
        /// </summary>
        public void OnBattleEvent(Sim.Battle battle, BattleEvent battleEvent)
        {
            _battle = battle;
            switch (battleEvent)
            {
                case DamageDealt dealt when dealt.Amount > 0:
                    Enemy.Play(FighterClips.Hit, TimeAtQb(battle, dealt.PositionQb));
                    break;
                case DamageTaken taken when taken.Amount > 0:
                    Player.Play(FighterClips.Hit, TimeAtQb(battle, taken.PositionQb));
                    break;
                case InputJudged judged:
                    Player.PlayStrikeAt(FighterClips.ForSlot(judged.Slot), judged.PositionQb);
                    break;
                case BattleEnded ended:
                    var loser = ended.Outcome == BattleOutcome.Won ? Enemy : Player;
                    loser.Play(FighterClips.Death, TimeAtQb(battle, ended.PositionQb), hold: true);
                    break;
            }
        }

        /// <summary>Starts the clips the chart calls for by an audio time and renders both fighters at it.</summary>
        public void Render(int audioTimeMs)
        {
            ScheduleEnemy(audioTimeMs);
            Enemy.Render(audioTimeMs);
            Player.Render(audioTimeMs);
            RenderAmbience(audioTimeMs);
            RenderedAtMs = audioTimeMs;
            HasRendered = true;
        }

        /// <summary>
        /// The arena's moving dressing, where its art ships: the cloud band, two copies side by
        /// side so it can drift without an end, shown only inside the open sky between the
        /// trees; and the fireflies at their places in the reference.
        /// </summary>
        private void BuildAmbience(Transform root)
        {
            var catalogue = VisualCatalogue.Active;
            if (catalogue.Has(BackgroundKind, CloudsId))
            {
                var sprite = catalogue.Sprite(BackgroundKind, CloudsId);
                var band = new GameObject("Clouds");
                band.transform.SetParent(root, false);
                _clouds = band.transform;
                _cloudsSpan = sprite.bounds.size.x * CloudsScale;
                float centreY = CloudsTopY - sprite.bounds.size.y * CloudsScale / 2f;
                for (int i = 0; i < 2; i++)
                {
                    var copy = new GameObject("Band" + (i + 1));
                    copy.transform.SetParent(band.transform, false);
                    copy.transform.localPosition = new Vector3(i * _cloudsSpan, centreY, 0f);
                    copy.transform.localScale = new Vector3(CloudsScale, CloudsScale, 1f);
                    var renderer = copy.AddComponent<SpriteRenderer>();
                    renderer.sprite = sprite;
                    renderer.sortingOrder = CloudsOrder;
                    renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                }

                var window = new GameObject("Sky");
                window.transform.SetParent(root, false);
                var topLeft = ReferencePoint(SkyWindow.x, SkyWindow.y);
                var bottomRight = ReferencePoint(SkyWindow.z, SkyWindow.w);
                var white = VisualCatalogue.White;
                window.transform.localPosition = new Vector3((topLeft.x + bottomRight.x) / 2f, (topLeft.y + bottomRight.y) / 2f, 0f);
                window.transform.localScale = new Vector3(
                    (bottomRight.x - topLeft.x) / Mathf.Max(0.0001f, white.bounds.size.x),
                    (topLeft.y - bottomRight.y) / Mathf.Max(0.0001f, white.bounds.size.y),
                    1f);
                var mask = window.AddComponent<SpriteMask>();
                mask.sprite = white;
                mask.alphaCutoff = 0f;
            }

            if (catalogue.Has(BackgroundKind, FireflyId))
            {
                var sprite = catalogue.Sprite(BackgroundKind, FireflyId);
                var swarm = new GameObject("Fireflies");
                swarm.transform.SetParent(root, false);
                foreach (var point in FireflyPoints)
                {
                    var fly = new GameObject("Firefly");
                    fly.transform.SetParent(swarm.transform, false);
                    var at = ReferencePoint(point.x, point.y);
                    fly.transform.localPosition = new Vector3(at.x, at.y, 0f);
                    fly.transform.localScale = new Vector3(CloudsScale, CloudsScale, 1f);
                    var renderer = fly.AddComponent<SpriteRenderer>();
                    renderer.sprite = sprite;
                    renderer.sortingOrder = FireflyOrder;
                    _fireflies.Add(renderer);
                }
            }
        }

        /// <summary>
        /// Moves the dressing to an audio time: the clouds drift left and wrap on their own
        /// width, and each firefly pulses out of step with its neighbours. Audio time only, like
        /// everything else on the stage.
        /// </summary>
        private void RenderAmbience(int audioTimeMs)
        {
            if (_clouds != null && _cloudsSpan > 0f)
            {
                float drift = Mathf.Repeat(audioTimeMs / 1000f * CloudsDriftPerSecond, _cloudsSpan);
                _clouds.localPosition = new Vector3(-drift, 0f, 0f);
            }

            for (int i = 0; i < _fireflies.Count; i++)
            {
                float phase = (audioTimeMs % FireflyPulseMs) / (float)FireflyPulseMs + i / (float)_fireflies.Count;
                float glow = 0.5f + 0.5f * Mathf.Sin(phase * 2f * Mathf.PI);
                _fireflies[i].color = new Color(1f, 1f, 1f, 0.35f + 0.65f * glow);
            }
        }

        /// <summary>
        /// Starts the enemy's clip for every charted action whose first frame is due: a Charge's
        /// wind-up loop when its telegraph begins (PRD 3.6.16), and the action's own clip
        /// <c>strike - 1</c> quarter beats before it lands, so the strike frame is the one on
        /// screen on the beat.
        /// </summary>
        private void ScheduleEnemy(int audioTimeMs)
        {
            var battle = _battle;
            if (battle == null || Enemy.Holding)
            {
                return;
            }

            foreach (var upcoming in battle.UpcomingActions(HorizonBeats))
            {
                if (upcoming.Index < _nextActionIndex)
                {
                    continue;
                }

                string? variant = FighterClips.ForAction(upcoming.Action.Kind);
                if (variant == null)
                {
                    _nextActionIndex = upcoming.Index + 1;
                    continue;
                }

                if (upcoming.Action.Kind == EnemyActionKind.Charge
                    && upcoming.Index != _windingUpIndex
                    && audioTimeMs >= TimeAtQb(battle, upcoming.TelegraphQb))
                {
                    _windingUpIndex = upcoming.Index;
                    Enemy.Play(FighterClips.Charge, TimeAtQb(battle, upcoming.TelegraphQb));
                }

                var clip = Enemy.Clip(variant);
                int startQb = Math.Max(0, upcoming.PositionQb - ((clip.StrikeFrame ?? 1) - 1));
                if (audioTimeMs < TimeAtQb(battle, startQb))
                {
                    break;
                }

                Enemy.PlayStrikeAt(variant, upcoming.PositionQb);
                _nextActionIndex = upcoming.Index + 1;
            }
        }

        private static int TimeAtQb(Sim.Battle battle, int positionQb)
        {
            return battle.BeatMap.TimeAtQb(Math.Max(0, positionQb));
        }

        private void LateUpdate()
        {
            // A Unity null check, not a C# one: the driver may already have been destroyed.
            var driver = _driver;
            if (driver == null || _battle == null)
            {
                return;
            }

            var clock = driver.Clock;
            if (clock == null || !clock.IsScheduled)
            {
                return;
            }

            Render(Math.Max(0, clock.NowMs));
        }
    }
}
