using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PastFuture.Application.Content;

namespace PastFuture.Tests.EditMode.Investigation
{
    // ADR-641 (M7 step 1). The formal evidence, mysteries, claims and endings, compared with the GDD tables in
    // Docs/Handover.md itself, so a typo in either column fails. Shared unchanged with headless. Handover ID 없음.
    public sealed class MainScenarioCaseTests
    {
        /// <summary>The GDD (appendix A) lines of Docs/Handover.md, found above the test assembly.</summary>
        private static string[] Gdd()
        {
            for (var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); folder != null; folder = folder.Parent)
            {
                var file = Path.Combine(folder.FullName, "Docs", "Handover.md");
                if (!File.Exists(file)) continue;
                var lines = File.ReadAllLines(file).SkipWhile(l => !l.StartsWith("## 부록 A.", StringComparison.Ordinal)).ToArray();
                Assert.That(lines, Is.Not.Empty, "Appendix A is missing.");
                return lines;
            }

            throw new FileNotFoundException("Docs/Handover.md was not found above the test assembly.");
        }

        /// <summary>The table rows of one GDD section, header and rule left out.</summary>
        private static string[][] Rows(string heading)
        {
            var section = Gdd().SkipWhile(l => !l.StartsWith("### " + heading, StringComparison.Ordinal)).Skip(1)
                .TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal) && !l.StartsWith("### ", StringComparison.Ordinal));
            return section.Where(l => l.StartsWith("| ", StringComparison.Ordinal))
                .Select(l => l.Trim('|', ' ').Split('|').Select(c => c.Trim()).ToArray())
                .Where(c => c[0] != "ID" && c[0] != "입증할 주장").ToArray();
        }

        private static IEnumerable<string> Ids(string prefix, int count) => Enumerable.Range(1, count).Select(n => $"{prefix}_{n:000}");

        [Test]
        public void Mysteries_AreTheRowsOfGdd81()
        {
            var all = MainScenarioCase.Mysteries();
            Assert.That(all.Select(m => m.Id), Is.EqualTo(Ids("M", 7)));
            Assert.That(all.Select(m => new[] { m.Id, m.Question, m.AuthorTruth }), Is.EqualTo(Rows("8.1")));
        }

        [Test]
        public void Evidence_IsTheRowsOfGdd82_InItsFourGroups()
        {
            var all = MainScenarioCase.AllEvidence();
            Assert.That(all.Select(e => e.Id), Is.EqualTo(Ids("E", 35)));
            Assert.That(all.Select(e => new[] { e.Id, e.Name, e.Custody, e.Content }), Is.EqualTo(Rows("8.2")));
            Assert.That(all.GroupBy(e => e.Group).Select(g => (g.Key, g.Count())), Is.EqualTo(new[]
            {
                (FormalEvidenceGroup.Encounter, 7), (FormalEvidenceGroup.Shelter, 10),
                (FormalEvidenceGroup.FamilyBusiness, 8), (FormalEvidenceGroup.MurderPlan, 10),
            }));
        }

        [Test]
        public void Holders_AreExactlyThePeopleTheCustodyColumnNames_AndNeverTheDead()
        {
            var people = MainScenarioCast.All().Where(p => p.IsPresentActor).ToDictionary(p => p.Name.Split('/')[0].Trim());
            foreach (var evidence in MainScenarioCase.AllEvidence())
            {
                var parts = Regex.Split(evidence.Custody, " 또는 ");
                var named = parts.All(people.ContainsKey) ? parts.Select(p => people[p].ContentId).ToArray() : Array.Empty<string>();
                Assert.That(evidence.Holders.Select(h => h.ContentId), Is.EqualTo(named), $"{evidence}: {evidence.Custody}");
                Assert.That(evidence.Holders.All(h => h.IsPresentActor), Is.True, evidence.ToString());
            }

            Assert.That(MainScenarioCase.AllEvidence().Count(e => e.Holders.Count > 0), Is.EqualTo(12));
        }

        [Test]
        public void Claims_AreTheRowsOfGdd89_AndNameOnlyDefinedEvidence()
        {
            var claims = MainScenarioCase.Claims();
            Assert.That(claims.Select(c => new[] { c.Name, c.Note }), Is.EqualTo(Rows("8.9")));
            var defined = new HashSet<string>(MainScenarioCase.AllEvidence().Select(e => e.Id));
            foreach (var claim in claims)
            {
                Assert.That(claim.Evidence, Is.EqualTo(Named(claim.Note)), claim.Name);
                Assert.That(claim.Evidence.All(defined.Contains), Is.True, claim.Name);
                Assert.That(claim.Evidence.Distinct().Count(), Is.GreaterThanOrEqualTo(2), claim.Name + " needs more than one route (GDD 8.9)");
            }
        }

        /// <summary>The evidence ids a GDD 8.9 row writes, ranges such as E_018~E_025 opened.</summary>
        private static string[] Named(string note)
        {
            var ids = new List<string>();
            foreach (Match match in Regex.Matches(note, "E_([0-9]{3})(?:~E_([0-9]{3}))?"))
            {
                var first = int.Parse(match.Groups[1].Value);
                var last = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : first;
                for (var n = first; n <= last; n++) ids.Add($"E_{n:000}");
            }

            return ids.ToArray();
        }

        [Test]
        public void Endings_AreTheRowsOfGdd122()
        {
            var all = MainScenarioCase.Endings();
            Assert.That(all.Select(e => e.Id), Is.EqualTo(Ids("END", 12)));
            Assert.That(all.Select(e => new[] { e.Id, e.Name, e.ConditionNote, e.ResultNote }), Is.EqualTo(Rows("12.2")));
        }

        [Test]
        public void TheAnswers_AreNotReachableFromOutsideTheApplicationLayer()
        {
            foreach (var type in new[] { typeof(MainScenarioCase), typeof(FormalMysteryDefinition), typeof(FormalEvidenceDefinition),
                typeof(FormalClaimDefinition), typeof(FormalEndingDefinition) })
                Assert.That(type.IsPublic, Is.False, type.Name);
            var friends = typeof(MainScenarioCase).Assembly
                .GetCustomAttributes(typeof(System.Runtime.CompilerServices.InternalsVisibleToAttribute), false)
                .Cast<System.Runtime.CompilerServices.InternalsVisibleToAttribute>().Select(a => a.AssemblyName);
            Assert.That(friends.Where(f => !f.StartsWith("PastFuture.Tests.", StringComparison.Ordinal)), Is.Empty);
        }
    }
}
