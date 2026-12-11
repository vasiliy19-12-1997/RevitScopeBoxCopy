using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace RevitScopeBoxCopy
{
    internal static class ScopeBoxTransfer
    {
        public static IList<Element> FindScopeBoxes(Document document)
        {
            using (var collector = new FilteredElementCollector(document))
            {
                return collector.OfCategory(BuiltInCategory.OST_VolumeOfInterest)
                    .WhereElementIsNotElementType()
                    .ToElements();
            }
        }

        public static IList<string> Copy(Document host, IReadOnlyList<ScopeBoxCopyRequest> requests)
        {
            var names = new ScopeBoxNames(FindScopeBoxes(host).Select(box => box.Name));
            var copies = new List<string>(requests.Count);
            var placements = requests.Select(request => request.Link).Distinct()
                .ToDictionary(link => link, link => link.Instance.GetTotalTransform());

            using (var transaction = new Transaction(host, "Копирование областей видимости из связи"))
            {
                if (transaction.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Revit не открыл транзакцию копирования.");

                foreach (ScopeBoxCopyRequest request in requests)
                {
                    LinkChoice link = request.Link;
                    ScopeBoxChoice scopeBox = request.Source;
                    try
                    {
                        Element source = link.Document.GetElement(scopeBox.Id);
                        ScopeBoxOutline target = ReadOutline(source, placements[link]);
                        var copiedIds = ElementTransformUtils.CopyElements(
                            link.Document, new[] { scopeBox.Id }, host, Transform.Identity, null);

                        var copiedBoxes = copiedIds.Select(host.GetElement)
                            .Where(element => element?.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_VolumeOfInterest)
                            .ToList();

                        if (copiedBoxes.Count != 1)
                            throw new InvalidOperationException("Revit должен вернуть одну новую область видимости.");

                        Element copy = copiedBoxes[0];
                        host.Regenerate();
                        AlignCopy(host, copy, target);

                        string name = names.Reserve(request.Name);
                        Rename(copy, name);
                        copies.Add(name);
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException(
                            $"{link} — «{scopeBox.Name}» (ID {scopeBox.Id.IntegerValue}). {exception.Message}", exception);
                    }
                }

                if (transaction.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit не подтвердил транзакцию копирования.");
            }

            return copies;
        }

        private static ScopeBoxOutline ReadOutline(Element box, Transform transform)
        {
            using (var options = new Options())
            {
                GeometryElement geometry = box.get_Geometry(options);
                if (geometry == null)
                    throw new InvalidOperationException("Геометрия области видимости недоступна.");

                var edges = geometry.OfType<Line>()
                    .Where(line => line.IsBound)
                    .Select(line => (
                        ToScopePoint(transform.OfPoint(line.GetEndPoint(0))),
                        ToScopePoint(transform.OfPoint(line.GetEndPoint(1)))));
                return new ScopeBoxOutline(edges);
            }
        }

        private static void AlignCopy(Document host, Element copy, ScopeBoxOutline target)
        {
            ScopeBoxOutline actual = ReadOutline(copy, Transform.Identity);
            if (actual.MatchesPosition(target))
                return;

            double angle = actual.RotationTo(target);
            bool wasPinned = copy.Pinned;
            if (wasPinned)
                copy.Pinned = false;

            if (angle != 0)
            {
                XYZ center = ToXyz(actual.Center);
                Line axis = Line.CreateBound(center, center + XYZ.BasisZ);
                ElementTransformUtils.RotateElement(host, copy.Id, axis, angle);
                host.Regenerate();
                actual = ReadOutline(copy, Transform.Identity);
            }

            ScopePoint shift = target.Center - actual.Center;
            if (shift.LengthSquared > 1e-16)
            {
                ElementTransformUtils.MoveElement(host, copy.Id, ToXyz(shift));
                host.Regenerate();
                actual = ReadOutline(copy, Transform.Identity);
            }

            if (!actual.MatchesPosition(target))
                throw new InvalidOperationException("После поворота и перемещения углы копии не совпали с углами исходной области.");

            if (wasPinned)
                copy.Pinned = true;
        }

        private static ScopePoint ToScopePoint(XYZ point) => new ScopePoint(point.X, point.Y, point.Z);

        private static XYZ ToXyz(ScopePoint point) => new XYZ(point.X, point.Y, point.Z);

        private static void Rename(Element copy, string name)
        {
            if (string.Equals(copy.Name, name, StringComparison.Ordinal))
                return;

            Parameter parameter = copy.get_Parameter(BuiltInParameter.VOLUME_OF_INTEREST_NAME);
            if (parameter == null || parameter.IsReadOnly || !parameter.Set(name))
                throw new InvalidOperationException($"Не удалось присвоить копии имя «{name}».");
        }
    }
}
