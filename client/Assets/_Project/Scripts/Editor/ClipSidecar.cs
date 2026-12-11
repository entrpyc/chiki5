#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Chiki.Sim.Data;

namespace Chiki.Client.Editor
{
    /// <summary>One clip's entry in a subject's sidecar: its length in beats, whether it loops and which frame strikes.</summary>
    public sealed record ClipSpec(string Variant, int Beats, bool Loop, int? StrikeFrame);

    /// <summary>
    /// How a subject's frames stand on the stage: the size they are drawn at against 100 pixels
    /// per unit, in thousandths, and how many source pixels of empty margin lie under the feet.
    /// Art drawn larger than it is shown carries a scale under 1000; art with no entry is drawn
    /// as it is, standing on its bottom edge.
    /// </summary>
    public sealed record StageSpec(int ScaleThousandths, int GroundPx)
    {
        public static readonly StageSpec Default = new StageSpec(1000, 0);
    }

    /// <summary>
    /// The sidecar beside a subject's frames, <c>&lt;kind&gt;_&lt;subject&gt;.clips.json</c>,
    /// giving each clip's length in beats, loop flag and strike frame (docs/plan.md, Asset
    /// conventions). Frames are numbered from 1, as the files are.
    ///
    /// <code>
    /// {
    ///   "stage": { "scale": 0.35, "ground": 53 },
    ///   "clips": {
    ///     "idle":        { "beats": 2, "loop": true },
    ///     "attack-left": { "beats": 1, "loop": false, "strikeFrame": 2 }
    ///   }
    /// }
    /// </code>
    /// </summary>
    public static class ClipSidecar
    {
        /// <summary>
        /// Reads the optional <c>stage</c> block of a sidecar. A sidecar without one, or one that
        /// cannot be read, gives <see cref="StageSpec.Default"/>; <see cref="TryRead"/> is what
        /// reports a broken file.
        /// </summary>
        public static StageSpec ReadStage(string fullPath)
        {
            if (!File.Exists(fullPath))
            {
                return StageSpec.Default;
            }

            try
            {
                var stage = JsonValue.Parse(File.ReadAllText(fullPath)).Optional("stage");
                if (stage == null)
                {
                    return StageSpec.Default;
                }

                int scale = stage.Optional("scale")?.AsThousandths() ?? 1000;
                int ground = stage.Optional("ground")?.AsInt() ?? 0;
                return scale > 0 ? new StageSpec(scale, ground) : StageSpec.Default;
            }
            catch (Exception)
            {
                return StageSpec.Default;
            }
        }

        /// <summary>Reads a sidecar; false with a reason when the file is missing or malformed.</summary>
        public static bool TryRead(string fullPath, out IReadOnlyDictionary<string, ClipSpec> clips, out string error)
        {
            clips = new Dictionary<string, ClipSpec>();
            error = "";
            if (!File.Exists(fullPath))
            {
                error = "no sidecar " + Path.GetFileName(fullPath) + " sits beside the frames";
                return false;
            }

            try
            {
                var document = JsonValue.Parse(File.ReadAllText(fullPath));
                var members = document["clips"];
                var read = new Dictionary<string, ClipSpec>(StringComparer.Ordinal);
                foreach (string variant in members.MemberNames)
                {
                    var entry = members[variant];
                    int beats = entry["beats"].AsInt();
                    if (beats <= 0)
                    {
                        error = "clip '" + variant + "' lasts " + beats + " beats; a clip lasts at least one";
                        return false;
                    }

                    bool loop = entry.Optional("loop")?.AsBool() ?? false;
                    int? strike = entry.Optional("strikeFrame")?.AsInt();
                    if (strike.HasValue && strike.Value < 1)
                    {
                        error = "clip '" + variant + "' has strike frame " + strike.Value + "; frames count from 1";
                        return false;
                    }

                    read[variant] = new ClipSpec(variant, beats, loop, strike);
                }

                clips = read;
                return true;
            }
            catch (Exception exception)
            {
                error = Path.GetFileName(fullPath) + " could not be read: " + exception.Message;
                return false;
            }
        }
    }
}
