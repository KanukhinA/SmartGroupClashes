using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SmartGroupClashes
{
    internal enum MepElementKind { Unknown, Pipe, Duct, CableTray, Box }
    internal enum CrossSectionKind { Unknown, Round, Rectangular }

    internal sealed class MepSizeLimits
    {
        internal const string PipeKey = "ExclusionPipeSizeLimitMm";
        internal const string DuctKey = "ExclusionDuctSizeLimitMm";
        internal const string CableTrayKey = "ExclusionCableTraySizeLimitMm";
        internal const string BoxKey = "ExclusionBoxSizeLimitMm";
        internal static readonly MepSizeLimits Default = Uniform(PipeExclusionRule.DefaultSizeLimitMm);

        internal double PipeMm { get; }
        internal double DuctMm { get; }
        internal double CableTrayMm { get; }
        internal double BoxMm { get; }
        internal bool IsValid => PipeExclusionRule.IsPositiveFinite(PipeMm)
            && PipeExclusionRule.IsPositiveFinite(DuctMm)
            && PipeExclusionRule.IsPositiveFinite(CableTrayMm)
            && PipeExclusionRule.IsPositiveFinite(BoxMm);

        internal MepSizeLimits(double pipeMm, double ductMm, double cableTrayMm, double boxMm)
        {
            PipeMm = pipeMm;
            DuctMm = ductMm;
            CableTrayMm = cableTrayMm;
            BoxMm = boxMm;
        }

        internal static MepSizeLimits Uniform(double value) => new MepSizeLimits(value, value, value, value);

        internal double For(MepElementKind kind)
        {
            switch (kind)
            {
                case MepElementKind.Pipe: return PipeMm;
                case MepElementKind.Duct: return DuctMm;
                case MepElementKind.CableTray: return CableTrayMm;
                case MepElementKind.Box: return BoxMm;
                default: return 0;
            }
        }

        internal static bool TryParse(string pipe, string duct, string tray, string box, out MepSizeLimits limits)
        {
            limits = null;
            double p, d, t, b;
            if (!PipeExclusionRule.TryParseSizeLimitMm(pipe, out p)
                || !PipeExclusionRule.TryParseSizeLimitMm(duct, out d)
                || !PipeExclusionRule.TryParseSizeLimitMm(tray, out t)
                || !PipeExclusionRule.TryParseSizeLimitMm(box, out b)) return false;
            limits = new MepSizeLimits(p, d, t, b);
            return true;
        }

        // Явное пустое/ошибочное значение сохраняем для валидации в интерфейсе.
        internal static string ReadSetting(IDictionary<string, string> settings, string key)
        {
            string value;
            if (settings.TryGetValue(key, out value)) return value;
            if (settings.TryGetValue("ExclusionSizeLimitMm", out value)) return value;
            return PipeExclusionRule.DefaultSizeLimitMm.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Правило для труб, воздуховодов, лотков и коробов; размеры в миллиметрах.</summary>
    internal static class PipeExclusionRule
    {
        internal const double DefaultSizeLimitMm = 50;
        internal const double DefaultDistanceMm = 200;

        private static readonly string[] VisCodes =
        {
            "VK", "EOM", "SS", "OV", "ВК", "ЕОМ", "СС", "ОМ",
        };

        private static readonly Regex LengthPattern = new Regex(
            @"^\s*(?<number>\+?(?:\d+(?:[.,]\d+)?|[.,]\d+)(?:[eE][+-]?\d+)?)\s*(?<unit>mm|мм|cm|см|dm|дм|m|м|ft|in)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static MepElementKind GetElementKind(string value)
        {
            switch ((value ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "ТРУБЫ": case "PIPES": return MepElementKind.Pipe;
                case "ВОЗДУХОВОДЫ": case "DUCTS": return MepElementKind.Duct;
                case "ЛОТКИ": case "КАБЕЛЬНЫЕ ЛОТКИ": case "CABLE TRAYS": return MepElementKind.CableTray;
                case "КОРОБА": case "CONDUITS": return MepElementKind.Box;
                default: return MepElementKind.Unknown;
            }
        }

        internal static bool ContainsVisCode(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (string code in VisCodes)
            {
                if (value.IndexOf(code, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        internal static bool IsVisModelName(string modelName)
        {
            // Код в имени папки не определяет раздел самой модели.
            string name = (modelName ?? string.Empty).Trim();
            int separator = name.LastIndexOfAny(new[] { '\\', '/' });
            return ContainsVisCode(name.Substring(separator + 1));
        }

        /// <summary>Без единицы измерения строка считается неоднозначной и не используется.</summary>
        internal static bool TryParseLengthMm(string text, out double lengthMm)
        {
            lengthMm = 0;
            Match match = LengthPattern.Match(text ?? string.Empty);
            double number;
            if (!match.Success || !double.TryParse(match.Groups["number"].Value.Replace(',', '.'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return false;

            double scale;
            switch (match.Groups["unit"].Value.ToLowerInvariant())
            {
                case "mm": case "мм": scale = 1; break;
                case "cm": case "см": scale = 10; break;
                case "dm": case "дм": scale = 100; break;
                case "m": case "м": scale = 1000; break;
                case "ft": scale = 304.8; break;
                case "in": scale = 25.4; break;
                default: return false;
            }
            lengthMm = number * scale;
            return IsPositiveFinite(lengthMm);
        }

        internal static bool TrySetSection(PipeExclusionCandidate element, MepElementKind kind,
            double? diameterMm, double? widthMm, double? heightMm)
        {
            if (element == null) return false;
            element.Kind = MepElementKind.Unknown;
            element.Section = CrossSectionKind.Unknown;
            if (kind == MepElementKind.Unknown) return false;
            // Частично заданное прямоугольное сечение нельзя подменять диаметром.
            bool rectangular = kind == MepElementKind.CableTray
                || (kind != MepElementKind.Pipe && (widthMm.HasValue || heightMm.HasValue));
            if (rectangular)
            {
                if (!widthMm.HasValue || !heightMm.HasValue
                    || !IsPositiveFinite(widthMm.Value) || !IsPositiveFinite(heightMm.Value)) return false;
                element.WidthMm = widthMm.Value;
                element.HeightMm = heightMm.Value;
                element.Section = CrossSectionKind.Rectangular;
            }
            else
            {
                if (!diameterMm.HasValue || !IsPositiveFinite(diameterMm.Value)) return false;
                element.DiameterMm = diameterMm.Value;
                element.Section = CrossSectionKind.Round;
            }
            element.Kind = kind;
            return true;
        }

        internal static bool IsSmallElement(PipeExclusionCandidate element, MepSizeLimits sizeLimits = null)
        {
            MepSizeLimits limits = sizeLimits ?? MepSizeLimits.Default;
            if (!limits.IsValid) return false;
            double sizeLimitMm = element == null ? 0 : limits.For(element.Kind);
            if (element == null || !IsPositiveFinite(sizeLimitMm)) return false;
            if (element.Section == CrossSectionKind.Round)
                return IsPositiveFinite(element.DiameterMm) && element.DiameterMm < sizeLimitMm;
            return element.Section == CrossSectionKind.Rectangular
                && IsPositiveFinite(element.WidthMm) && element.WidthMm < sizeLimitMm
                && IsPositiveFinite(element.HeightMm) && element.HeightMm < sizeLimitMm;
        }

        internal static bool HasValidCenter(PipeExclusionCandidate pipe)
        {
            return pipe != null && IsFinite(pipe.X) && IsFinite(pipe.Y) && IsFinite(pipe.Z);
        }

        internal static bool IsValidDistanceMm(double value)
        {
            // Проверяется и квадрат: слишком большие/малые значения не должны искажать сравнение расстояний.
            return IsPositiveFinite(value) && IsPositiveFinite(value * value);
        }

        internal static bool TryParseDistanceMm(string text, out double distanceMm)
        {
            return TryParseSizeLimitMm(text, out distanceMm) && IsValidDistanceMm(distanceMm);
        }

        internal static bool TryParseSizeLimitMm(string text, out double sizeLimitMm)
        {
            return double.TryParse((text ?? string.Empty).Trim().Replace(',', '.'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out sizeLimitMm) && IsPositiveFinite(sizeLimitMm);
        }

        internal static bool Matches(PipeExclusionCandidate a, PipeExclusionCandidate b,
            bool includeSinglePipe = false, bool aIsIsolated = false, bool bIsIsolated = false,
            string modelNameA = null, string modelNameB = null, double distanceLimitMm = DefaultDistanceMm,
            MepSizeLimits sizeLimits = null)
        {
            if (!IsValidDistanceMm(distanceLimitMm) || !(sizeLimits ?? MepSizeLimits.Default).IsValid) return false;
            // В режиме одиночного элемента соседство блокирует утверждение, без перехода к правилу пары.
            if (includeSinglePipe)
                return (IsSmallElement(a, sizeLimits) && HasValidCenter(a) && aIsIsolated && IsVisModelName(modelNameB))
                    || (IsSmallElement(b, sizeLimits) && HasValidCenter(b) && bIsIsolated && IsVisModelName(modelNameA));
            if (!IsSmallElement(a, sizeLimits) || !IsSmallElement(b, sizeLimits)
                || !HasValidCenter(a) || !HasValidCenter(b)) return false;

            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz < distanceLimitMm * distanceLimitMm;
        }

        internal static bool IsPositiveFinite(double value)
        {
            return IsFinite(value) && value > 0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    internal sealed class PipeExclusionCandidate
    {
        internal MepElementKind Kind { get; set; }
        internal CrossSectionKind Section { get; set; }
        internal double DiameterMm { get; set; }
        internal double WidthMm { get; set; }
        internal double HeightMm { get; set; }
        internal double X { get; set; }
        internal double Y { get; set; }
        internal double Z { get; set; }
    }
}
