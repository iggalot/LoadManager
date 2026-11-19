using System.Windows.Controls.Primitives;
using BuildingModel.Checks;
using BuildingModel.Diagnostics;
using BuildingModel.Sketch;

namespace LoadManager.App
{
    /// <summary>
    /// The plan's view modes, layers, status filter and saved views (owner 2026-11-14, UI audit A1, A2), beside the plan's
    /// toggles: Grid, Issues and Top loads are the layers (a mode sets them; they still work one by one). A saved view is this
    /// app's own data in the project (<c>Views.loads</c>), saved with the loads.
    /// </summary>
    public partial class MainWindow
    {
        private ViewBar viewBar;
        private ToggleButton gridToggle, wallLoadsToggle;
        /// <summary>A view was saved or deleted since the last save (the loads' undo does not hold views).</summary>
        private bool viewsChanged;

        private static string ViewsKey => SavedViews.Key(SuiteApps.Loads);

        private ViewBar CreateViewBar()
        {
            viewBar = new ViewBar(sketch) { Margin = new System.Windows.Thickness(6, 0, 0, 0) };
            void Sync(ToggleButton b, bool on) { if (b != null) b.IsChecked = on; }
            viewBar.Layers.Add(new ViewLayer("grid", "Grid", () => sketch.ShowGrid, v => { sketch.ShowGrid = v; Sync(gridToggle, v); }));
            viewBar.Layers.Add(new ViewLayer("issues", "Issues", () => sketch.ShowIssues, v => { sketch.ShowIssues = v; Sync(issuesToggle, v); }, "The building model's issues on the plan"));
            viewBar.Layers.Add(new ViewLayer("toploads", "Top loads", () => showWallLoads, v => { showWallLoads = v; Sync(wallLoadsToggle, v); }, "Each wall's top load along it (D, L, Lr, S plf)"));
            viewBar.Layers.Add(new ViewLayer("ceilings", "Ceilings", () => sketch.ShowCeilings, v => sketch.ShowCeilings = v, "Each room's ceiling by kind: on the framing over it, dropped on its own joists, storage, vaulted, open to above (a legend)"));
            viewBar.Layers.Add(new ViewLayer("internal", "Internal forces", () => sketch.ShowInternalForces, v => sketch.SetInternalForces(v), "Both halves of each connection"));

            viewBar.Modes.Add(new ViewMode("Loads", "The loads on the plan: each wall's top load, the issues, each beam in its state", "issues", "toploads")
                              { Labels = LabelDensity.Normal, Status = StatusFilter.All });
            viewBar.Modes.Add(new ViewMode("Problems", "Only what fails or is NOT DESIGNED in colour, with the issues: the rest plain", "issues")
                              { Labels = LabelDensity.Critical, Status = StatusFilter.Problems });
            viewBar.Modes.Add(new ViewMode("Plain", "The plan alone: no loads written, no issues", "grid") { Labels = LabelDensity.Critical, Status = StatusFilter.All });
            viewBar.Modes.Add(new ViewMode("Forces", "Both halves of each connection, every value labelled", "toploads", "internal")
                              { Labels = LabelDensity.All, Status = StatusFilter.All });
            viewBar.ReadViews = () => SavedViews.Read(B, SuiteApps.Loads);
            viewBar.WriteViews = (views, what) =>
            {
                if (doc == null) return;
                if (viewOnly) { Say("View only: no view is saved."); return; }
                SavedViews.Write(B, SuiteApps.Loads, views);
                viewsChanged = true; // saved with the loads (Save)
                ShowTitle();
                Log.Info("Views", what);
                Say(what + " (saved with the project on Save).");
            };
            viewBar.Changed += (s, e) =>
            {
                Log.Info("Views", $"View: {viewBar.Mode ?? "custom"}; labels {LabelDensities.Name(sketch.Labels)}; {StatusFilters.Name(sketch.ShowStates)}");
                Title3D(); RefreshSide();
                sketch.Refresh();
            };
            viewBar.Fill();
            return viewBar;
        }

        private void ShowTitle() =>
            Title = $"{(string.IsNullOrEmpty(path) ? "No project" : System.IO.Path.GetFileName(path).Replace(ProjectFolder.ModelExtension, ""))}{(Dirty ? " *" : "")}{(viewOnly ? " (view only)" : "")} - Load Manager";
    }
}
