using System;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace SmartGroupClashes
{
    internal static class ExclusionConfigurationTests
    {
        private static int _checks;
        private static void Check(bool value, string message)
        {
            _checks++;
            if (!value) throw new Exception(message);
        }

        private static void Same(ExclusionConfiguration configuration, bool single)
        {
            Check(configuration.SizeLimits.PipeMm == 50.5 && configuration.SizeLimits.DuctMm == 200.25
                && configuration.SizeLimits.CableTrayMm == 150.125 && configuration.SizeLimits.BoxMm == 100.75,
                "All four independent category limits survive transfer");
            Check(configuration.DistanceMm == 350.5 && configuration.IncludeSingleElement == single,
                "Shared distance and mode survive transfer");
        }

        private static void Reject(string xml, string message)
        {
            bool rejected = false;
            try { ExclusionConfiguration.Parse(xml); }
            catch (FormatException) { rejected = true; }
            catch (XmlException) { rejected = true; }
            Check(rejected, message);
        }

        private static int Main(string[] args)
        {
            try
            {
                foreach (string culture in new[] { "ru-RU", "en-US" })
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                    foreach (bool single in new[] { false, true })
                    {
                        var original = new ExclusionConfiguration(new MepSizeLimits(50.5, 200.25, 150.125, 100.75), 350.5, single);
                        Same(ExclusionConfiguration.Parse(original.ToXml().ToString()), single);
                        Check(original.ToXml().ToString().Contains("50.5"), "File numbers use invariant culture: " + culture);
                    }
                }
                var good = new ExclusionConfiguration(new MepSizeLimits(50.5, 200.25, 150.125, 100.75), 350.5, true);
                string xml = good.ToXml().ToString();
                Reject("", "Empty file rejected");
                Reject("<config />", "Unrelated configuration rejected");
                Reject(xml.Replace("formatVersion=\"1\"", "formatVersion=\"2\""), "Future version rejected");
                Reject(xml.Replace("lengthUnit=\"mm\"", "lengthUnit=\"m\""), "Different units rejected");
                foreach (string attribute in new[] { "pipes", "ducts", "cableTrays", "boxes" })
                {
                    foreach (string invalid in new[] { "0", "-1", "NaN", "Infinity", "abc", "" })
                    {
                        XDocument changed = good.ToXml();
                        changed.Root.Element("SizeLimits").SetAttributeValue(attribute, invalid);
                        Reject(changed.ToString(), "Invalid category limit rejected: " + attribute);
                    }
                    XDocument missing = good.ToXml();
                    missing.Root.Element("SizeLimits").Attribute(attribute).Remove();
                    Reject(missing.ToString(), "Missing category limit rejected: " + attribute);
                }
                foreach (string invalid in new[] { "0", "-1", "NaN", "Infinity", "1e200", "1e-200", "" })
                {
                    XDocument changed = good.ToXml();
                    changed.Root.Element("DistanceMm").Value = invalid;
                    Reject(changed.ToString(), "Invalid distance rejected: " + invalid);
                }
                foreach (string section in new[] { "SizeLimits", "DistanceMm", "IncludeSingleElement" })
                {
                    XDocument missing = good.ToXml();
                    missing.Root.Element(section).Remove();
                    Reject(missing.ToString(), "Missing section rejected: " + section);
                    XDocument duplicate = good.ToXml();
                    duplicate.Root.Add(new XElement(duplicate.Root.Element(section)));
                    Reject(duplicate.ToString(), "Duplicate section rejected: " + section);
                }
                Reject(xml.Replace("<IncludeSingleElement>true</IncludeSingleElement>", "<IncludeSingleElement>maybe</IncludeSingleElement>"), "Invalid mode rejected");
                Reject(xml.Replace("</SmartGroupClashesExclusions>", "<Unknown /></SmartGroupClashesExclusions>"), "Unknown sections rejected");
                Reject("<!DOCTYPE SmartGroupClashesExclusions [<!ENTITY value '50'>]>" + xml, "DTD rejected");
                Reject("<broken", "Malformed XML rejected");

                Directory.CreateDirectory(args[0]);
                string path = Path.Combine(args[0], "Конфигурация исключений.sgcexclusions.xml");
                good.Save(path);
                Same(ExclusionConfiguration.Load(path), true);
                var updated = new ExclusionConfiguration(good.SizeLimits, good.DistanceMm, false);
                updated.Save(path);
                Same(ExclusionConfiguration.Load(path), false);
                string before = File.ReadAllText(path);
                bool lockedRejected = false;
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { good.Save(path); }
                    catch (IOException) { lockedRejected = true; }
                }
                Check(lockedRejected && File.ReadAllText(path) == before, "Failed overwrite preserves existing configuration");
                Check(Directory.GetFiles(args[0], ".sgcexclusions-*.tmp").Length == 0, "No temporary files remain after success or failure");
                Console.WriteLine("PASS: " + _checks + " exclusion configuration checks");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex);
                return 1;
            }
        }
    }
}
