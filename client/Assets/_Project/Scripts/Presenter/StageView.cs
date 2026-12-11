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
    /// The stage the battle is fought on (PRD 3.14.1, P5.1 to P5.3): the arena behind everything,
    /// the enemy standing on the right facing left and the player on the left facing right, both
    /// on the stone at the arena's floor line and both behind the HUD. Every position is measured
    /// in the artist's 2560 by 1440 battle reference.
    ///
    /// The arena is stacked from the artist's layers, back to front: the stars, the moon, the
    /// clouds, the back trees, the front trees and the ground with its stone, then the fireflies.
    /// The three in the sky drift left at their own speeds, the farthest slowest, which is the
    /// whole of the parallax: the trees and the ground never move. While the layers are owed the
    /// flat <c>arena</c> picture stands in, still.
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
        /// <summary>The arena's kind in the visual catalogue (P5.3), and the id of the flat picture drawn while the layers are owed.</summary>
        public const string BackgroundKind = "bg";
        public const string BackgroundId = "arena";

        /// <summary>The arena's layers, back to front (operator art, 2026-12-11). The stars and the ground are the two the stack cannot do without.</summary>
        public const string StarsId = "stars";
        public const string MoonId = "moon";
        public const string CloudsId = "clouds";
        public const string BackTreesId = "back-trees";
        public const string FrontTreesId = "front-trees";
        public const string GroundId = "ground";

        /// <summary>The firefly hung over the arena at each of <see cref="FireflyPoints"/>.</summary>
        public const string FireflyId = "firefly";

        /// <summary>The kinds the two fighters' clips are catalogued under.</summary>
        public const string PlayerKind = "player";
        public const string EnemyKind = "enemy";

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

        /// <summary>The width of the battle reference, in its own pixels.</summary>
        public const float ReferenceWidth = 2560f;

        /// <summary>The floor line in world units: the fighters' feet stand 818 px down the reference frame, on the stone.</summary>
        public const float FloorY = (720f - 818f) * ReferenceUnit;

        /// <summary>Where each fighter stands, measured in the reference: the player left of centre, the enemy just right of it.</summary>
        public const float PlayerStandX = (1030.5f - 1280f) * ReferenceUnit;
        public const float EnemyStandX = (1301f - 1280f) * ReferenceUnit;

        /// <summary>
        /// The sorting orders that stack the arena back to front, all of it behind the fighters
        /// and those behind the HUD. <see cref="BackgroundOrder"/> is the backmost picture's: the
        /// stars, or the flat arena while the layers are owed.
        /// </summary>
        public const int BackgroundOrder = -200;
        public const int MoonOrder = -195;
        public const int CloudsOrder = -190;
        public const int BackTreesOrder = -188;
        public const int FrontTreesOrder = -186;
        public const int GroundOrder = -184;
        public const int FireflyOrder = -180;
        public const int FighterOrder = -100;

        /// <summary>
        /// Reference pixels each sky layer drifts left in one second of audio time. The farther
        /// the layer, the slower it goes; that difference is the parallax.
        /// </summary>
        public const float StarsDriftPerSecond = 3f;
        public const float MoonDriftPerSecond = 5f;
        public const float CloudsDriftPerSecond = 16f;

        /// <summary>
        /// Reference pixels the copies of a band that fills its picture overlap by, so no line of
        /// the clear colour opens where one ends and the next begins.
        /// </summary>
        public const float SeamOverlapPx = 2f;

        /// <summary>
        /// The top-left corner of each layer that is not the whole frame, in reference pixels,
        /// measured against the battle reference: where the moon and the cloud band start
        /// before they drift, and where the back trees stand.
        /// </summary>
        private static readonly Vector2 MoonAt = new Vector2(1669f, 224f);
        private static readonly Vector2 CloudsAt = new Vector2(628f, 18f);
        private static readonly Vector2 BackTreesAt = new Vector2(19f, 368f);

        /// <summary>The firefly is drawn at half the reference's size.</summary>
        public const float FireflyScale = 0.5f * ReferenceUnit * BattleHud.PixelsPerUnit;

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
        private SpriteRenderer? _frame;
        private readonly System.Collections.Generic.List<Drifter> _drifters = new System.Collections.Generic.List<Drifter>();
        private readonly System.Collections.Generic.List<SpriteRenderer> _fireflies = new System.Collections.Generic.List<SpriteRenderer>();

        /// <summary>The backmost picture of the arena: the first copy of the stars, or the flat arena while the layers are owed.</summary>
        public SpriteRenderer Background { get; private set; } = null!;

        /// <summary>Whether the arena is stacked from its layers; false while the stars or the ground are owed and the flat arena stands in.</summary>
        public bool Layered { get; private set; }

        /// <summary>The sky layers that drift, back to front: the stars, the moon and the clouds, each where its art ships.</summary>
        public System.Collections.Generic.IReadOnlyList<Drifter> Drifters => _drifters;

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

            stage.Layered = VisualCatalogue.Active.Has(BackgroundKind, StarsId) && VisualCatalogue.Active.Has(BackgroundKind, GroundId);
            if (stage.Layered)
            {
                stage.BuildLayers(root.transform);
            }
            else
            {
                stage.BuildFlatArena(root.transform);
            }

            stage.BuildFireflies(root.transform);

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
        /// Whether the arena covers everything a camera frames (P5.3). It is measured on the
        /// picture that never moves: the ground of the stacked arena, or the flat one.
        /// </summary>
        public bool Covers(Camera camera)
        {
            if (camera == null || _frame == null || _frame.sprite == null)
            {
                return false;
            }

            const float slack = 0.001f;
            var bounds = _frame.bounds;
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

        /// <summary>The flat arena, drawn whole and still while the layers are owed.</summary>
        private void BuildFlatArena(Transform root)
        {
            var backdrop = new GameObject("Arena");
            backdrop.transform.SetParent(root, false);
            Background = backdrop.AddComponent<SpriteRenderer>();
            bool arenaShipped = VisualCatalogue.Active.Has(BackgroundKind, BackgroundId);
            Background.sprite = VisualCatalogue.Active.Sprite(BackgroundKind, BackgroundId);
            Background.sortingOrder = BackgroundOrder;
            if (arenaShipped && Background.sprite.bounds.size.y > 0f)
            {
                // The arena is the whole reference frame, so it is drawn at the height of the camera's.
                float fit = FrameHeight / Background.sprite.bounds.size.y;
                backdrop.transform.localScale = new Vector3(fit, fit, 1f);
            }

            _frame = Background;
        }

        /// <summary>
        /// Stacks the arena from its layers, back to front. The stars and the clouds are bands:
        /// copies side by side that wrap on their own width, so they drift without an end. The
        /// moon is one sprite that crosses the frame and comes back in from the right. The trees
        /// and the ground stand still. A layer between the stars and the ground that is owed is
        /// simply left out.
        /// </summary>
        private void BuildLayers(Transform root)
        {
            var catalogue = VisualCatalogue.Active;

            // The stars carry the night sky's gradient, which only changes top to bottom, so the
            // copies can overlap by a hair without the join showing.
            var stars = catalogue.Sprite(BackgroundKind, StarsId);
            float starsSpan = Mathf.Max(1f, stars.rect.width - SeamOverlapPx);
            var starsBand = Band(root, "Stars", stars, BackgroundOrder, 0f, starsSpan);
            Background = starsBand.GetChild(0).GetComponent<SpriteRenderer>();
            _drifters.Add(new Drifter(StarsId, starsBand, 0f, starsSpan, starsSpan, StarsDriftPerSecond));

            if (catalogue.Has(BackgroundKind, MoonId))
            {
                var moon = catalogue.Sprite(BackgroundKind, MoonId);
                var body = new GameObject("Moon").transform;
                body.SetParent(root, false);
                Still(body, "Sprite", moon, MoonOrder, 0f, MoonAt.y);

                // The moon leaves whole on the left before it comes back in on the right.
                float width = moon.rect.width;
                _drifters.Add(new Drifter(MoonId, body, MoonAt.x, ReferenceWidth + width, width, MoonDriftPerSecond));
            }

            if (catalogue.Has(BackgroundKind, CloudsId))
            {
                var clouds = catalogue.Sprite(BackgroundKind, CloudsId);
                float span = Mathf.Max(1f, clouds.rect.width);
                var band = Band(root, "Clouds", clouds, CloudsOrder, CloudsAt.y, span);
                _drifters.Add(new Drifter(CloudsId, band, CloudsAt.x, span, span, CloudsDriftPerSecond));
            }

            if (catalogue.Has(BackgroundKind, BackTreesId))
            {
                Still(root, "BackTrees", catalogue.Sprite(BackgroundKind, BackTreesId), BackTreesOrder, BackTreesAt.x, BackTreesAt.y);
            }

            if (catalogue.Has(BackgroundKind, FrontTreesId))
            {
                Still(root, "FrontTrees", catalogue.Sprite(BackgroundKind, FrontTreesId), FrontTreesOrder, 0f, 0f);
            }

            _frame = Still(root, "Ground", catalogue.Sprite(BackgroundKind, GroundId), GroundOrder, 0f, 0f);
        }

        /// <summary>
        /// One layer drawn at the reference's size with its top-left corner on a point of the
        /// reference, measured from its parent's own origin.
        /// </summary>
        private static SpriteRenderer Still(Transform parent, string name, Sprite sprite, int sortingOrder, float leftPx, float topPx)
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(parent, false);

            // One pixel of the art is one pixel of the reference, whatever the sprite's own pivot.
            float scale = ReferenceUnit * sprite.pixelsPerUnit;
            var corner = ReferencePoint(leftPx, topPx);
            layer.transform.localPosition = new Vector3(corner.x - sprite.bounds.min.x * scale, corner.y - sprite.bounds.max.y * scale, 0f);
            layer.transform.localScale = new Vector3(scale, scale, 1f);

            var renderer = layer.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            return renderer;
        }

        /// <summary>
        /// A band of copies of one sprite side by side, a span apart, the first with its left
        /// edge on the frame's: as many as cover the frame wherever the band has drifted to.
        /// </summary>
        private static Transform Band(Transform root, string name, Sprite sprite, int sortingOrder, float topPx, float spanPx)
        {
            var band = new GameObject(name).transform;
            band.SetParent(root, false);
            int copies = Mathf.CeilToInt(ReferenceWidth / spanPx) + 1;
            for (int i = 0; i < copies; i++)
            {
                Still(band, "Band" + (i + 1), sprite, sortingOrder, i * spanPx, topPx);
            }

            return band;
        }

        /// <summary>The fireflies at their places in the reference, where their art ships.</summary>
        private void BuildFireflies(Transform root)
        {
            var catalogue = VisualCatalogue.Active;
            if (!catalogue.Has(BackgroundKind, FireflyId))
            {
                return;
            }

            var sprite = catalogue.Sprite(BackgroundKind, FireflyId);
            var swarm = new GameObject("Fireflies");
            swarm.transform.SetParent(root, false);
            foreach (var point in FireflyPoints)
            {
                var fly = new GameObject("Firefly");
                fly.transform.SetParent(swarm.transform, false);
                var at = ReferencePoint(point.x, point.y);
                fly.transform.localPosition = new Vector3(at.x, at.y, 0f);
                fly.transform.localScale = new Vector3(FireflyScale, FireflyScale, 1f);
                var renderer = fly.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sortingOrder = FireflyOrder;
                _fireflies.Add(renderer);
            }
        }

        /// <summary>
        /// Moves the dressing to an audio time: every sky layer to where it has drifted, and each
        /// firefly through its pulse, out of step with its neighbours. Audio time only, like
        /// everything else on the stage.
        /// </summary>
        private void RenderAmbience(int audioTimeMs)
        {
            foreach (var drifter in _drifters)
            {
                drifter.Body.localPosition = new Vector3(drifter.LeftAt(audioTimeMs) * ReferenceUnit, 0f, 0f);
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

    /// <summary>
    /// One sky layer of the arena that drifts left with audio time and wraps (operator art,
    /// 2026-12-11). Its left edge starts <see cref="StartPx"/> along the reference frame, moves
    /// <see cref="SpeedPx"/> reference pixels a second, and every <see cref="SpanPx"/> it has
    /// travelled it is back where it began. <see cref="LeadPx"/> is how far left of the frame
    /// the edge may stand: a band's own span, so its copies always cover the frame, or the
    /// moon's width, so it is out of sight when it jumps back to the right.
    /// </summary>
    public readonly struct Drifter
    {
        public Drifter(string id, Transform body, float startPx, float spanPx, float leadPx, float speedPx)
        {
            Id = id;
            Body = body;
            StartPx = startPx;
            SpanPx = spanPx;
            LeadPx = leadPx;
            SpeedPx = speedPx;
        }

        /// <summary>The layer's id in the visual catalogue.</summary>
        public string Id { get; }

        /// <summary>The transform that is moved; the layer's sprites hang under it.</summary>
        public Transform Body { get; }

        public float StartPx { get; }

        public float SpanPx { get; }

        public float LeadPx { get; }

        public float SpeedPx { get; }

        /// <summary>Where the layer's left edge stands at an audio time, in reference pixels from the frame's left edge.</summary>
        public float LeftAt(int audioTimeMs)
        {
            float travelled = audioTimeMs / 1000f * SpeedPx;
            return Mathf.Repeat(StartPx + LeadPx - travelled, SpanPx) - LeadPx;
        }
    }
}
