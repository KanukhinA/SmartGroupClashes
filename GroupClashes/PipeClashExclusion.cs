using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Clash;

namespace SmartGroupClashes
{
    /// <summary>Читает исходные элементы и утверждает отдельные коллизии без изменения групп.</summary>
    internal static class PipeClashExclusion
    {
        private sealed class ResultContext
        {
            internal ClashResult Result;
            internal string TestName;
            internal string GroupPath;
        }

        private sealed class ElementReadResult
        {
            internal ModelItem Item;
            internal PipeExclusionCandidate Candidate;
            internal bool MissingData;
            internal string SkipReason;
        }

        internal static ClashExclusionSummary Apply(Document document, IEnumerable<ClashTest> tests, bool includeSinglePipe,
            double distanceMm, MepSizeLimits sizeLimits)
        {
            if (!PipeExclusionRule.IsValidDistanceMm(distanceMm))
                throw new ArgumentOutOfRangeException(nameof(distanceMm), "Укажите положительное расстояние в миллиметрах.");
            if (sizeLimits == null || !sizeLimits.IsValid)
                throw new ArgumentOutOfRangeException(nameof(sizeLimits), "Укажите положительные допустимые размеры сечения для всех четырёх категорий.");
            double scaleToMm = UnitConversion.ScaleFactor(document.Units, Units.Millimeters);
            if (!PipeExclusionRule.IsPositiveFinite(scaleToMm))
                throw new InvalidOperationException("Не удалось определить единицы документа.");

            var summary = new ClashExclusionSummary();
            var cache = new Dictionary<ModelItem, ElementReadResult>();
            var modelNames = new Dictionary<ModelItem, string>();
            PipeNeighborhoodIndex<ModelItem> neighborhood = null;
            var matches = new List<ClashResult>();
            var seen = new HashSet<Guid>();
            foreach (ResultContext context in tests.SelectMany(test => Walk(test, test.DisplayName, string.Empty)))
            {
                ClashResult result = context.Result;
                if (result.Guid != Guid.Empty && !seen.Add(result.Guid)) continue;
                summary.Examined++;
                void Skip(string reason, bool missingData = false, bool alreadyClosed = false)
                {
                    summary.Skip(new SkippedClash(context.TestName, context.GroupPath, result.DisplayName,
                        DescribeStatus(result.Status), result.Guid == Guid.Empty ? string.Empty : result.Guid.ToString("D"), reason),
                        missingData, alreadyClosed);
                }
                if (result.Status == ClashResultStatus.Approved || result.Status == ClashResultStatus.Resolved)
                {
                    Skip(result.Status == ClashResultStatus.Approved ? "Уже утверждена" : "Уже устранена", alreadyClosed: true);
                    continue;
                }

                if (result.Item1 == null || result.Item2 == null)
                {
                    Skip("Нет элемента коллизии", true);
                    continue;
                }
                ElementReadResult a = ReadElement(result.Item1, scaleToMm, cache);
                ElementReadResult b = ReadElement(result.Item2, scaleToMm, cache);
                if (result.Item1.Equals(result.Item2) || (a.Item != null && a.Item.Equals(b.Item)))
                {
                    Skip("Обе стороны ссылаются на один элемент");
                    continue;
                }
                bool hasSmallElement = PipeExclusionRule.IsSmallElement(a.Candidate, sizeLimits)
                    || PipeExclusionRule.IsSmallElement(b.Candidate, sizeLimits);
                bool aIsIsolated = false;
                bool bIsIsolated = false;
                string modelNameA = null;
                string modelNameB = null;
                if (includeSinglePipe && hasSmallElement)
                {
                    modelNameA = ReadSourceModelName(result.Item1, modelNames);
                    modelNameB = ReadSourceModelName(result.Item2, modelNames);
                    bool aHasVisPartner = PipeExclusionRule.IsSmallElement(a.Candidate, sizeLimits)
                        && PipeExclusionRule.IsVisModelName(modelNameB);
                    bool bHasVisPartner = PipeExclusionRule.IsSmallElement(b.Candidate, sizeLimits)
                        && PipeExclusionRule.IsVisModelName(modelNameA);
                    if (!aHasVisPartner && !bHasVisPartner)
                    {
                        bool missingModel = (PipeExclusionRule.IsSmallElement(a.Candidate, sizeLimits) && string.IsNullOrWhiteSpace(modelNameB))
                            || (PipeExclusionRule.IsSmallElement(b.Candidate, sizeLimits) && string.IsNullOrWhiteSpace(modelNameA));
                        Skip(missingModel ? "Не определено имя модели второго участника"
                            : "В имени модели второго участника не найден код ВИС", missingModel);
                        continue;
                    }
                    // Все четыре типа, без фильтра по размеру, разделу, видимости и выбранным тестам.
                    if (neighborhood == null) neighborhood = BuildNeighborhood(document, scaleToMm, distanceMm);
                    if (!neighborhood.IsComplete)
                    {
                        Skip("Не удалось определить положение всех труб, воздуховодов, лотков и коробов модели", true);
                        continue;
                    }
                    if ((aHasVisPartner && !neighborhood.Contains(a.Item))
                        || (bHasVisPartner && !neighborhood.Contains(b.Item)))
                    {
                        Skip("Элемент не найден в общем поиске труб, воздуховодов, лотков и коробов модели", true);
                        continue;
                    }
                    aIsIsolated = aHasVisPartner
                        && neighborhood.IsIsolated(a.Item, a.Candidate);
                    bIsIsolated = bHasVisPartner
                        && neighborhood.IsIsolated(b.Item, b.Candidate);
                }

                // Категория второго элемента произвольна, но его исходная модель обязана быть моделью ВИС.
                if (PipeExclusionRule.Matches(a.Candidate, b.Candidate, includeSinglePipe, aIsIsolated, bIsIsolated,
                    modelNameA, modelNameB, distanceMm, sizeLimits))
                {
                    matches.Add(result);
                    continue;
                }
                if (includeSinglePipe && hasSmallElement)
                {
                    Skip($"Рядом есть другая труба, воздуховод, лоток или короб (радиус {distanceMm:G} мм)");
                    continue;
                }
                if (a.MissingData || b.MissingData)
                {
                    Skip(a.MissingData ? a.SkipReason : b.SkipReason, true);
                    continue;
                }
                if (a.Candidate == null || b.Candidate == null)
                    Skip(a.Candidate == null ? a.SkipReason : b.SkipReason);
                else if (!PipeExclusionRule.IsSmallElement(a.Candidate, sizeLimits)
                    || !PipeExclusionRule.IsSmallElement(b.Candidate, sizeLimits))
                    Skip("Размер сечения не меньше допуска своей категории: проверяется диаметр либо обе стороны прямоугольника");
                else Skip($"Расстояние между центрами не меньше {distanceMm:G} мм");
            }

            if (matches.Count == 0) return summary;
            DocumentClashTests data = document.GetClash().TestsData;
            using (Transaction transaction = document.BeginTransaction("SmartGroupClashes — исключение элементов ВИС"))
            {
                foreach (ClashResult result in matches)
                {
                    // Поле «Утвердил» сохраняется: правило меняет только статус.
#if Version2026
                    data.TestsEditResultStatus(result, ClashResultStatus.Approved, result.ApprovedBy);
#else
                    string approvedBy = result.ApprovedBy;
                    data.TestsEditResultStatus(result, ClashResultStatus.Approved);
                    data.TestsEditResultApprovedBy(result, approvedBy);
#endif
                }
                transaction.Commit();
            }
            summary.Approved = matches.Count;
            return summary;
        }

        private static IEnumerable<ResultContext> Walk(GroupItem group, string testName, string groupPath)
        {
            foreach (SavedItem child in group.Children)
            {
                var result = child as ClashResult;
                if (result != null) yield return new ResultContext { Result = result, TestName = testName, GroupPath = groupPath };
                else
                {
                    var subgroup = child as GroupItem;
                    if (subgroup != null)
                    {
                        string nestedPath = string.IsNullOrEmpty(groupPath) ? subgroup.DisplayName : groupPath + " / " + subgroup.DisplayName;
                        foreach (ResultContext nested in Walk(subgroup, testName, nestedPath)) yield return nested;
                    }
                }
            }
        }

        private static string DescribeStatus(ClashResultStatus status)
        {
            switch (status)
            {
                case ClashResultStatus.New: return "Новая";
                case ClashResultStatus.Active: return "Активная";
                case ClashResultStatus.Reviewed: return "Проверенная";
                case ClashResultStatus.Approved: return "Утверждена";
                case ClashResultStatus.Resolved: return "Устранена";
                default: return status.ToString();
            }
        }

        private static ElementReadResult ReadElement(ModelItem source, double scaleToMm,
            Dictionary<ModelItem, ElementReadResult> cache)
        {
            if (source == null) return Missing("Нет элемента коллизии");
            ElementReadResult cached;
            if (cache.TryGetValue(source, out cached)) return cached;

            ElementReadResult value;
            try
            {
                value = ReadElementCore(source, scaleToMm);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException
                || ex is NotSupportedException || ex is System.Runtime.InteropServices.COMException)
            {
                value = Missing("Ошибка чтения свойств или геометрии");
            }
            cache[source] = value;
            return value;
        }

        private static ElementReadResult ReadElementCore(ModelItem source, double scaleToMm)
        {
            // Коллизия может ссылаться на вложенную геометрию элемента.
            // Останавливаемся на первом элементе с категорией, не подменяя его родительской моделью.
            for (ModelItem item = source; item != null; item = item.Parent)
            {
                DataProperty category = FindObjectProperty(item, "Категория", "Category");
                if (category == null) continue;
                MepElementKind kind = PipeExclusionRule.GetElementKind(ReadText(category.Value));
                if (kind == MepElementKind.Unknown)
                    return new ElementReadResult { SkipReason = "Участник коллизии не является трубой, воздуховодом, лотком или коробом" };
                if (!HasVisCode(item))
                    return new ElementReadResult { SkipReason = "В свойствах «Элемент» не найден код ВИС" };

                PipeExclusionCandidate candidate = ReadCenter(item, scaleToMm);
                if (candidate == null) return Missing("Нет геометрии или корректных координат элемента");
                if (!PipeExclusionRule.TrySetSection(candidate, kind,
                    ReadDimension(item, scaleToMm, "Диаметр", "Diameter"),
                    ReadDimension(item, scaleToMm, "Ширина", "Width"),
                    ReadDimension(item, scaleToMm, "Высота", "Height")))
                    return Missing("Не найден диаметр либо ширина и высота сечения, или их единицы не определены");
                return new ElementReadResult { Item = item, Candidate = candidate };
            }
            return Missing("Не найдено свойство «Объект → Категория»");
        }

        private static PipeNeighborhoodIndex<ModelItem> BuildNeighborhood(Document document, double scaleToMm,
            double distanceMm)
        {
            var index = new PipeNeighborhoodIndex<ModelItem>(distanceMm);
            var search = new Search();
            search.Selection.SelectAll();
            search.Locations = SearchLocations.DescendantsAndSelf;
            search.PruneBelowMatch = false;
            // Проверяем наличие свойства, затем читаем его значение сами: поддерживаются и строки,
            // и NamedConstant. Никакие текущие выделения, видимость или выбранные тесты не используются.
            foreach (string category in new[] { "Объект", "Object", "Element" })
                foreach (string property in new[] { "Категория", "Category" })
                    search.SearchConditions.AddGroup(new[] { SearchCondition.HasPropertyByDisplayName(category, property) });

            foreach (ModelItem item in search.FindAll(document, true))
            {
                try
                {
                    DataProperty category = FindObjectProperty(item, "Категория", "Category");
                    if (category == null || PipeExclusionRule.GetElementKind(ReadText(category.Value)) == MepElementKind.Unknown) continue;
                    // Размер сечения и код ВИС соседа не нужны.
                    index.Add(item, ReadCenter(item, scaleToMm));
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException
                    || ex is NotSupportedException || ex is System.Runtime.InteropServices.COMException)
                {
                    index.MarkIncomplete();
                }
            }
            return index;
        }

        private static PipeExclusionCandidate ReadCenter(ModelItem item, double scaleToMm)
        {
            BoundingBox3D bounds = item.BoundingBox();
            if (bounds == null || bounds.IsEmpty) return null;
            Point3D center = bounds.Center;
            var candidate = new PipeExclusionCandidate
            {
                X = center.X * scaleToMm, Y = center.Y * scaleToMm, Z = center.Z * scaleToMm,
            };
            return PipeExclusionRule.HasValidCenter(candidate) ? candidate : null;
        }

        private static ElementReadResult Missing(string reason)
        {
            return new ElementReadResult { MissingData = true, SkipReason = reason };
        }

        private static DataProperty FindObjectProperty(ModelItem item, params string[] names)
        {
            foreach (PropertyCategory category in item.PropertyCategories)
            {
                if (!IsName(category.DisplayName, "Объект", "Object", "Element")) continue;
                foreach (DataProperty property in category.Properties)
                    if (IsName(property.DisplayName, names)) return property;
            }
            return null;
        }

        private static string ReadSourceModelName(ModelItem source, Dictionary<ModelItem, string> cache)
        {
            string name;
            if (cache.TryGetValue(source, out name)) return name;
            name = string.Empty;
            try
            {
                // Ссылка коллизии может вести на вложенную геометрию: ищем ближайший узел файла.
                // Имя NWD/NWF всего документа и свойства произвольных элементов не используются.
                for (ModelItem item = source; item != null; item = item.Parent)
                {
                    Model model = item.Model;
                    if (model == null) continue;
                    name = model.SourceFileName;
                    if (string.IsNullOrWhiteSpace(name)) name = model.FileName;
                    if (string.IsNullOrWhiteSpace(name)) name = model.RootItem?.DisplayName;
                    break;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException
                || ex is NotSupportedException || ex is System.Runtime.InteropServices.COMException)
            {
                // Неопределённая модель не даёт права автоматически утверждать коллизию.
                name = string.Empty;
            }
            cache[source] = name ?? string.Empty;
            return cache[source];
        }

        private static bool HasVisCode(ModelItem element)
        {
            // Код раздела может храниться в имени исходного файла на родителе элемента.
            for (ModelItem item = element; item != null; item = item.Parent)
            {
                foreach (PropertyCategory category in item.PropertyCategories)
                {
                    if (!IsName(category.DisplayName, "Элемент", "Item")) continue;
                    foreach (DataProperty property in category.Properties)
                        if (PipeExclusionRule.ContainsVisCode(ReadText(property.Value))) return true;
                }
            }
            return false;
        }

        private static double? ReadDimension(ModelItem item, double scaleToMm, params string[] names)
        {
            DataProperty property = FindObjectProperty(item, names);
            if (property == null) return null;
            double dimensionMm;
            // NaN отличает присутствующее некорректное свойство от отсутствующего.
            return TryReadLength(property.Value, scaleToMm, out dimensionMm) ? dimensionMm : double.NaN;
        }

        private static bool TryReadLength(VariantData value, double scaleToMm, out double lengthMm)
        {
            // DoubleLength хранится в единицах документа; текст обязан содержать единицу.
            if (value.IsDoubleLength)
            {
                lengthMm = value.ToDoubleLength() * scaleToMm;
                return PipeExclusionRule.IsPositiveFinite(lengthMm);
            }
            return PipeExclusionRule.TryParseLengthMm(ReadText(value), out lengthMm);
        }

        private static string ReadText(VariantData value)
        {
            if (value.IsDisplayString) return value.ToDisplayString();
            if (value.IsNamedConstant) return value.ToNamedConstant().DisplayName;
            if (value.IsIdentifierString) return value.ToIdentifierString();
            return string.Empty;
        }

        private static bool IsName(string actual, params string[] names)
        {
            return names.Any(name => string.Equals((actual ?? string.Empty).Trim(), name,
                StringComparison.OrdinalIgnoreCase));
        }
    }
}
