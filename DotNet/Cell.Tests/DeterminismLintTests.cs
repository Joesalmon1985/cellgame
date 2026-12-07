using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>Source lint for Cell.Sim: integers only, no wall clock, no System.Random, no UnityEngine,
    /// no unordered collections in simulation code (the registry's ordered SortedDictionary is allowed).</summary>
    public class DeterminismLintTests
    {
        [Test]
        public void CellSimSourcesFollowTheDeterminismRules()
        {
            var forbidden = new[]
            {
                (@"\bfloat\b", "float"), (@"\bdouble\b", "double"), (@"\bdecimal\b", "decimal"),
                (@"DateTime", "wall clock"), (@"Stopwatch", "wall clock"), (@"Environment\.TickCount", "wall clock"),
                (@"System\.Random|new Random\(", "System.Random"), (@"UnityEngine", "UnityEngine"),
                (@"(?<!Sorted)Dictionary<", "unordered Dictionary"), (@"HashSet<", "HashSet"), (@"Parallel\.", "parallel loops"),
                (@"GetHashCode\(", "GetHashCode"),
            };
            foreach (var f in Src.SimFiles)
            {
                string rel = Src.Rel(f);
                string text = Regex.Replace(File.ReadAllText(f), @"//.*", ""); // ignore comments
                foreach (var (pattern, what) in forbidden)
                    Assert.That(Regex.IsMatch(text, pattern), Is.False, rel + " uses " + what);
            }
        }
    }
}
