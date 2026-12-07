using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace SmartGroupClashes
{
    /// <summary>Переносимая конфигурация только правила исключений, без списка проверок и группировки.</summary>
    internal sealed class ExclusionConfiguration
    {
        internal MepSizeLimits SizeLimits { get; }
        internal double DistanceMm { get; }
        internal bool IncludeSingleElement { get; }

        internal ExclusionConfiguration(MepSizeLimits sizeLimits, double distanceMm, bool includeSingleElement)
        {
            if (sizeLimits == null || !sizeLimits.IsValid) throw new ArgumentException("Некорректные допуски размеров сечения.", nameof(sizeLimits));
            if (!PipeExclusionRule.IsValidDistanceMm(distanceMm)) throw new ArgumentOutOfRangeException(nameof(distanceMm));
            SizeLimits = sizeLimits;
            DistanceMm = distanceMm;
            IncludeSingleElement = includeSingleElement;
        }

        internal XDocument ToXml()
        {
            return new XDocument(new XElement("SmartGroupClashesExclusions",
                new XAttribute("formatVersion", "1"), new XAttribute("lengthUnit", "mm"),
                new XElement("SizeLimits", new XAttribute("pipes", SizeLimits.PipeMm), new XAttribute("ducts", SizeLimits.DuctMm),
                    new XAttribute("cableTrays", SizeLimits.CableTrayMm), new XAttribute("boxes", SizeLimits.BoxMm)),
                new XElement("DistanceMm", DistanceMm), new XElement("IncludeSingleElement", IncludeSingleElement)));
        }

        private static XmlReaderSettings ReaderSettings => new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024,
        };

        internal static ExclusionConfiguration Parse(string xml)
        {
            using (var text = new StringReader(xml ?? string.Empty))
            using (var reader = XmlReader.Create(text, ReaderSettings)) return Read(reader);
        }

        internal static ExclusionConfiguration Load(string path)
        {
            using (var reader = XmlReader.Create(path, ReaderSettings)) return Read(reader);
        }

        private static XElement RequiredElement(XElement root, string name)
        {
            var elements = root.Elements(name).ToList();
            if (elements.Count != 1) throw new FormatException("Конфигурация должна содержать один раздел «" + name + "».");
            return elements[0];
        }

        private static ExclusionConfiguration Read(XmlReader reader)
        {
            XElement root = XDocument.Load(reader).Root;
            if (root == null || root.Name != "SmartGroupClashesExclusions")
                throw new FormatException("Файл не является конфигурацией исключений SmartGroupClashes.");
            if ((string)root.Attribute("formatVersion") != "1") throw new FormatException("Неподдерживаемая версия конфигурации исключений.");
            if ((string)root.Attribute("lengthUnit") != "mm") throw new FormatException("Размеры конфигурации должны быть заданы в миллиметрах (mm).");
            if (root.Elements().Any(e => e.Name != "SizeLimits" && e.Name != "DistanceMm" && e.Name != "IncludeSingleElement"))
                throw new FormatException("В конфигурации есть неизвестные разделы.");
            XElement sizes = RequiredElement(root, "SizeLimits");
            MepSizeLimits limits;
            if (!MepSizeLimits.TryParse((string)sizes.Attribute("pipes"), (string)sizes.Attribute("ducts"),
                (string)sizes.Attribute("cableTrays"), (string)sizes.Attribute("boxes"), out limits))
                throw new FormatException("Все четыре допуска сечения должны быть положительными числами.");
            double distance;
            if (!PipeExclusionRule.TryParseDistanceMm(RequiredElement(root, "DistanceMm").Value, out distance))
                throw new FormatException("Допустимое расстояние должно быть положительным числом.");
            bool single;
            if (!bool.TryParse(RequiredElement(root, "IncludeSingleElement").Value.Trim(), out single))
                throw new FormatException("Не определён режим одиночного элемента (true/false).");
            return new ExclusionConfiguration(limits, distance, single);
        }

        internal void Save(string path)
        {
            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(destination), ".sgcexclusions-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) ToXml().Save(stream);
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
