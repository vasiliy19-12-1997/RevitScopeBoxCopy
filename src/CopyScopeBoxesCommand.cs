using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevitScopeBoxCopy
{
    [Transaction(TransactionMode.Manual)]
    public sealed class CopyScopeBoxesCommand : IExternalCommand
    {
        internal const string Title = "Копировать области видимости из связей";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication application = commandData.Application;
            UIDocument uiDocument = application.ActiveUIDocument;
            Document host = uiDocument?.Document;
            if (host == null || host.IsFamilyDocument || host.IsReadOnly)
            {
                TaskDialog.Show(Title, "Откройте проект Revit, доступный для редактирования.");
                return Result.Cancelled;
            }

            try
            {
                List<LinkChoice> links = FindLinks(host);
                if (links.Count == 0)
                {
                    TaskDialog.Show(Title, "В проекте нет загруженных связей Revit.");
                    return Result.Cancelled;
                }

                if (links.All(link => link.ScopeBoxes.Count == 0))
                {
                    TaskDialog.Show(Title, "В загруженных связях Revit нет областей видимости.");
                    return Result.Cancelled;
                }

                var selection = uiDocument.Selection.GetElementIds();
                var preselected = links.Where(link => selection.Contains(link.Instance.Id)).Take(2).ToList();
                LinkChoice initialLink = preselected.Count == 1 ? preselected[0] : null;

                using (var dialog = new ScopeBoxDialog(links, initialLink))
                {
                    if (dialog.ShowDialog(new RevitWindow(application.MainWindowHandle)) != DialogResult.OK)
                        return Result.Cancelled;

                    IList<string> copies = ScopeBoxTransfer.Copy(host, dialog.SelectedRequests);
                    ShowResult(copies);
                }

                return Result.Succeeded;
            }
            catch (Exception exception)
            {
                message = $"Не удалось скопировать области видимости. {exception.Message}";
                return Result.Failed;
            }
        }

        private static List<LinkChoice> FindLinks(Document host)
        {
            using (var collector = new FilteredElementCollector(host))
            {
                var links = new List<LinkChoice>();
                var scopeBoxesByType = new Dictionary<ElementId, IReadOnlyList<ScopeBoxChoice>>();
                foreach (RevitLinkInstance instance in collector.OfClass(typeof(RevitLinkInstance)))
                {
                    ElementId typeId = instance.GetTypeId();
                    if (host.GetElement(typeId) is RevitLinkType linkType && linkType.IsNestedLink)
                        continue;

                    Document source = instance.GetLinkDocument();
                    if (source == null)
                        continue;

                    if (!scopeBoxesByType.TryGetValue(typeId, out IReadOnlyList<ScopeBoxChoice> scopeBoxes))
                    {
                        scopeBoxes = ScopeBoxTransfer.FindScopeBoxes(source)
                            .Select(box => new ScopeBoxChoice(box.Id, box.Name))
                            .OrderBy(box => box.Name, StringComparer.CurrentCultureIgnoreCase)
                            .ThenBy(box => box.Id.IntegerValue)
                            .ToList();
                        scopeBoxesByType.Add(typeId, scopeBoxes);
                    }

                    links.Add(new LinkChoice(instance, source, scopeBoxes, source.ProjectInformation?.BuildingName));
                }

                return links.OrderBy(link => link.Instance.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(link => link.Instance.Id.IntegerValue)
                    .ToList();
            }
        }

        private static void ShowResult(IList<string> copies)
        {
            var dialog = new TaskDialog(Title)
            {
                MainInstruction = $"Скопировано областей видимости — {copies.Count}",
                MainContent = copies.Count == 1
                    ? $"В текущем проекте создана область «{copies[0]}»."
                    : "В текущем проекте созданы области видимости.",
                ExpandedContent = copies.Count > 1 ? string.Join(Environment.NewLine, copies) : string.Empty
            };
            dialog.Show();
        }

        private sealed class RevitWindow : IWin32Window
        {
            public RevitWindow(IntPtr handle) { Handle = handle; }

            public IntPtr Handle { get; }
        }
    }

    internal sealed class LinkChoice
    {
        private readonly string label;

        public LinkChoice(RevitLinkInstance instance, Document document, IReadOnlyList<ScopeBoxChoice> scopeBoxes, string buildingName)
        {
            Instance = instance;
            Document = document;
            ScopeBoxes = scopeBoxes;
            BuildingName = buildingName;
            label = $"{instance.Name}  [ID {instance.Id.IntegerValue}]";
        }

        public RevitLinkInstance Instance { get; }
        public Document Document { get; }
        public IReadOnlyList<ScopeBoxChoice> ScopeBoxes { get; }
        public string BuildingName { get; }

        public override string ToString() => label;
    }

    internal sealed class ScopeBoxChoice
    {
        public ScopeBoxChoice(ElementId id, string name)
        {
            Id = id;
            Name = name;
        }

        public ElementId Id { get; }
        public string Name { get; }

        public override string ToString() => $"{Name}  [ID {Id.IntegerValue}]";
    }

    internal sealed class ScopeBoxCopyRequest
    {
        public ScopeBoxCopyRequest(LinkChoice link, ScopeBoxChoice source, string name)
        {
            Link = link;
            Source = source;
            Name = name;
        }

        public LinkChoice Link { get; }
        public ScopeBoxChoice Source { get; }
        public string Name { get; }
    }
}
