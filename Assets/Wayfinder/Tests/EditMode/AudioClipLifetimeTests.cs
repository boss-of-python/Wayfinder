using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Wayfinder.Tests
{
    /// <summary>
    /// REM-001 / KI-065: runtime-created <c>AudioClip</c>s are native objects, and Unity does not
    /// collect them when a scene unloads. Every view that synthesises clips in <c>Awake</c> must
    /// stop its sources and destroy those clips in <c>OnDestroy</c>, otherwise each
    /// Title -> VerticalSlice -> WorldShell round trip leaks audio memory on the device — a leak
    /// no desktop editor session shows, because the editor process outlives the scene.
    ///
    /// The behaviour itself is exercised by
    /// <c>Tests/PlayMode/AudioClipLifetimePlayModeTests</c> in the editor. This test is the part
    /// that runs headlessly and in CI: it reads the view sources and fails if a view creates
    /// clips without releasing them, so a later refactor cannot quietly drop the cleanup.
    /// </summary>
    public class AudioClipLifetimeTests
    {
        static readonly string[] Views =
        {
            "Presentation/Audio/VehicleAudioView.cs",
            "Presentation/Audio/AmbientAudioView.cs",
        };

        static string RepoRoot
        {
            get
            {
#if UNITY_5_3_OR_NEWER
                string content = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Wayfinder", "Content"));
                return Path.GetFullPath(Path.Combine(content, "..", "..", ".."));
#else
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
#endif
            }
        }

        static string Scripts => Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts");

        static string Read(string relative) => File.ReadAllText(Path.Combine(Scripts, relative));

        /// <summary>Body of a method, from its declaration to the matching closing brace.</summary>
        static string MethodBody(string source, string signature)
        {
            int start = source.IndexOf(signature, StringComparison.Ordinal);
            if (start < 0) return string.Empty;
            int open = source.IndexOf('{', start);
            if (open < 0) return string.Empty;
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}')
                {
                    depth--;
                    if (depth == 0) return source.Substring(open, i - open + 1);
                }
            }
            return string.Empty;
        }

        [Test]
        public void EveryAudioViewReleasesEachClipSourceOnDestroy()
        {
            var problems = new List<string>();
            foreach (string view in Views)
            {
                string source = Read(view);
                string onDestroy = MethodBody(source, "void OnDestroy()");
                if (onDestroy.Length == 0)
                {
                    problems.Add(view + ": no OnDestroy() — runtime clips created in Awake would leak (REM-001)");
                    continue;
                }
                if (onDestroy.IndexOf("ProceduralAudio.ReleaseSource(", StringComparison.Ordinal) < 0)
                    problems.Add(view + ": OnDestroy() does not call ProceduralAudio.ReleaseSource");

                // Every AudioSource field that can hold a procedural clip must be released by name.
                int released = 0;
                foreach (Match m in Regex.Matches(source, @"\bAudioSource\s+(_\w+)\s*;"))
                {
                    string field = m.Groups[1].Value;
                    if (onDestroy.IndexOf("ReleaseSource(" + field + ")", StringComparison.Ordinal) >= 0) released++;
                    else problems.Add(view + ": audio source " + field + " is not released in OnDestroy()");
                }
                if (released == 0) problems.Add(view + ": OnDestroy() releases no audio source at all");
            }
            CollectionAssert.IsEmpty(problems);
        }

        [Test]
        public void ReleaseSourceStopsTheSourceAndDestroysTheClip()
        {
            string body = MethodBody(Read("Presentation/Audio/ProceduralAudio.cs"), "public static void ReleaseSource(AudioSource source)");
            Assert.IsNotEmpty(body, "ProceduralAudio.ReleaseSource must exist");
            StringAssert.Contains("source.Stop()", body);
            StringAssert.Contains("source.clip = null", body);
            StringAssert.Contains("Destroy(clip)", body);
        }

        [Test]
        public void AnyViewThatSynthesisesClipsDeclaresOnDestroy()
        {
            // Guards the next audio view, not just today's two: a new file that calls a
            // ProceduralAudio clip factory must also say what happens to those clips.
            var missing = new List<string>();
            var factory = new Regex(@"ProceduralAudio\.(EngineHum|Noise|Click|UiTone|FromSamples)\s*\(");
            foreach (string file in Directory.GetFiles(Path.Combine(Scripts, "Presentation"), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(file);
                if (!factory.IsMatch(source)) continue;
                if (source.IndexOf("void OnDestroy(", StringComparison.Ordinal) < 0)
                    missing.Add(Path.GetFileName(file));
            }
            CollectionAssert.IsEmpty(missing, "these files create procedural clips but never release them");
        }
    }
}
