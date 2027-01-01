using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FluentMath.Tests
{
    // the automation names of the keys:
    // every key a screen reader cannot name from a plain key label carries its own automation name
    public class AccessibilityTests
    {
        // the keys whose visible text already is their name: the angle key, the two unit pickers and the unit values
        // (the digits are skipped in the test itself)
        private static readonly HashSet<string> NamedByTheirText = new HashSet<string>
        {
            "cmd_angle_cycle", "UnitButton1_Click", "UnitButton2_Click", "{x:Bind PickCommand}"
        };

        [Theory]
        [InlineData("Views", "StandardPage")]
        [InlineData("Views", "ScientificPage")]
        [InlineData("Controls", "ConverterPanel")]
        public void EveryKeyHasAnAutomationName(string folder, string file)
        {
            string views = Path.GetDirectoryName(Vocabulary.PageMarkupPath(file))!;
            string markup = File.ReadAllText(Path.Combine(views, "..", folder, file + ".xaml"));

            int checkedKeys = 0;
            foreach (Match button in Regex.Matches(markup, "<Button\\b[^>]*>"))
            {
                string tag = button.Value;
                Match key = Regex.Match(tag, "CommandParameter=\"([^\"]*)\"");
                if (!key.Success) key = Regex.Match(tag, "Click=\"([^\"]*)\"");
                if (!key.Success) key = Regex.Match(tag, "Command=\"([^\"]*)\"");
                if (!key.Success) continue; // a panel opener, named by its title

                string sign = key.Groups[1].Value;
                if (Regex.IsMatch(sign, "^[0-9]$") || NamedByTheirText.Contains(sign)) continue;

                Assert.True(tag.Contains("AutomationProperties.Name=\""), $"{file}: {sign} has no automation name");
                checkedKeys++;
            }

            Assert.True(checkedKeys > 5, $"{file}: no keys found");
        }
    }
}
