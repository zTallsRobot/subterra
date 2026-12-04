using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Subterra.Core.Config;
using Xunit;

namespace Subterra.Core.Tests
{
    /// <summary>Task 36: both languages have the same keys, and every #Subterra_ key used in cfg or code exists.</summary>
    public class LocalizationTests
    {
        private static readonly Regex KeyPattern = new Regex(@"#Subterra_[A-Za-z0-9_]+");

        private static string RepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "Subterra.sln")))
            {
                dir = Path.GetDirectoryName(dir);
            }

            return dir ?? throw new DirectoryNotFoundException("Subterra.sln not found above the test folder");
        }

        private static HashSet<string> Keys(string language)
        {
            // Every file of that language: <language>.cfg and the topic files (ScienceLogs-<language>.cfg...).
            var keys = new HashSet<string>();
            string folder = Path.Combine(RepoRoot(), "GameData", "Subterra", "Localization");
            string[] files = Directory.GetFiles(folder, "*" + language + ".cfg");
            Assert.NotEmpty(files);
            foreach (string path in files)
            {
                CfgNode root = CfgText.Parse(File.ReadAllText(path)).Single(n => n.Name == "Localization");
                CfgNode lang = root.GetNode(language);
                Assert.NotNull(lang);
                foreach (var v in lang.Values)
                {
                    Assert.True(keys.Add(v.Key), $"{v.Key} twice in the {language} files");
                }
            }

            return keys;
        }

        [Fact]
        public void SameKeysInBothLanguages()
        {
            HashSet<string> en = Keys("en-us"), es = Keys("es-es");
            Assert.Empty(en.Except(es));
            Assert.Empty(es.Except(en));
        }

        [Fact]
        public void EveryUsedKeyExists()
        {
            string root = RepoRoot();
            HashSet<string> en = Keys("en-us");
            var files = Directory.EnumerateFiles(Path.Combine(root, "GameData"), "*.cfg", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Localization" + Path.DirectorySeparatorChar))
                .Concat(Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
                    .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)));
            var missing = new List<string>();
            foreach (string file in files)
            {
                foreach (Match m in KeyPattern.Matches(File.ReadAllText(file)))
                {
                    // Keys built at run time from a prefix ("#Subterra_Biome_" + id) are checked by the biome tests.
                    if (m.Value.EndsWith("_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!en.Contains(m.Value))
                    {
                        missing.Add($"{m.Value} in {Path.GetFileName(file)}");
                    }
                }
            }

            Assert.Empty(missing.Distinct());
        }

        [Fact]
        public void EveryImpactLayerHasANameAndAStory()
        {
            HashSet<string> en = Keys("en-us");
            foreach (string name in Subterra.Core.Environment.ImpactUnderground.LayerNames)
            {
                Assert.Contains("#Subterra_Layer_" + name, en);
                Assert.Contains("#Subterra_Exp_Core_" + name, en);
            }
        }

        [Fact]
        public void EveryGuideTopicHasATitleAndAText()
        {
            // The guide lives in the KSP assembly: its topics are read from its source.
            string source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Subterra", "UI", "SubterraGuide.cs"));
            Match list = Regex.Match(source, @"Topics =\s*\{([^}]*)\}");
            Assert.True(list.Success, "the guide's topic list");
            var topics = Regex.Matches(list.Groups[1].Value, "\"(\\w+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            Assert.True(topics.Count >= 10, topics.Count + " topics");
            HashSet<string> en = Keys("en-us");
            foreach (string topic in topics)
            {
                Assert.Contains("#Subterra_Help_" + topic + "_title", en);
                Assert.Contains("#Subterra_Help_" + topic + "_text", en);
            }
        }

        [Fact]
        public void EveryGeologicSpanAndUnitHasAName()
        {
            HashSet<string> en = Keys("en-us");
            foreach (string key in Subterra.Core.Environment.GeologicTime.AllKeys)
            {
                Assert.Contains("#Subterra_Geo_" + key, en);
            }

            foreach (string unit in Subterra.Core.Environment.GeologicTime.Units)
            {
                Assert.Contains("#Subterra_Geo_Unit_" + unit, en);
            }
        }

        [Fact]
        public void EveryZoneHasABiomeName()
        {
            HashSet<string> en = Keys("en-us");
            foreach (Subterra.Core.Model.ZoneKind zone in Enum.GetValues(typeof(Subterra.Core.Model.ZoneKind)))
            {
                if (zone != Subterra.Core.Model.ZoneKind.None)
                {
                    Assert.Contains("#Subterra_Biome_" + zone, en);
                }
            }
        }
    }
}
