using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using BuildingModel.Diagnostics;
using BuildingModel.Model;
using BuildingModel.Sketch;
using LoadManager;

namespace LoadManager.App
{
    /// <summary>
    /// The layout of the plan and the panel, and the results grid (owner 2026-11-14, UI audit C, §5.4): one switch, Plan /
    /// Split / Results (Ctrl+1/2/3), as in every app. The panel on the right has two pages, Selection (what is picked) and
    /// Results: the joists, the rafters, the beams (the Joists window's check) and the walls' top loads, worst first. In
    /// Results the panel takes the window and the grid shows every column. A row picked selects its member on the plan.
    /// </summary>
    public sealed partial class MainWindow
    {
        private readonly ResultsGrid resultsGrid = new ResultsGrid { Margin = new Thickness(8, 4, 8, 8) };
        private readonly LayoutSwitch layoutSwitch = new LayoutSwitch { Margin = new Thickness(8, 0, 8, 0) };
        private ToggleButton selectionPage, resultsPage;
        private ScrollViewer sideScroll;
        private ColumnDefinition planColumn, sideColumn;
        private GridSplitter sideSplitter;
        private FrameworkElement planHost;
        private Border sideHost;
        private GridLength sideWidth = new GridLength(380);
        private bool resultsShown;          // the panel's page: the results (else the selection)
        private int resultsStamp, resultsFilled = -1;

        /// <summary>The plan and the panel side by side, the bar between, the panel's two pages.</summary>
        private Grid BuildLayout(FrameworkElement center, Border sideBorder)
        {
            planHost = center;
            sideHost = sideBorder;
            if (sideBorder.Child is ScrollViewer old) old.Content = null; // the selection page moves into the panel's pages
            sideBorder.Child = null;
            sideScroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            selectionPage = Ui.Toggle("", "Selection", "What is picked on the plan: its loads and where they come from", (s, e) => ShowPage(false));
            resultsPage = Ui.Toggle("", "Results", "Every joist, rafter and beam checked, and the walls' top loads: worst first, filtered and sorted. A row picked selects it on the plan.", (s, e) => ShowPage(true));
            var pages = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 8, 2) };
            pages.Children.Add(selectionPage);
            pages.Children.Add(resultsPage);
            var panel = new DockPanel();
            DockPanel.SetDock(pages, Dock.Top);
            panel.Children.Add(pages);
            panel.Children.Add(sideScroll);
            panel.Children.Add(resultsGrid);
            sideBorder.Width = double.NaN;
            sideBorder.Child = panel;

            var grid = new Grid();
            planColumn = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 };
            sideColumn = new ColumnDefinition { Width = sideWidth, MinWidth = 0 };
            grid.ColumnDefinitions.Add(planColumn);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(sideColumn);
            sideSplitter = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch, Background = Ui.Line,
                                              ResizeBehavior = GridResizeBehavior.PreviousAndNext, ToolTip = "Drag to give the plan or the panel more room" };
            Grid.SetColumn(center, 0);
            Grid.SetColumn(sideSplitter, 1);
            Grid.SetColumn(sideBorder, 2);
            grid.Children.Add(center);
            grid.Children.Add(sideSplitter);
            grid.Children.Add(sideBorder);

            resultsGrid.RowPicked += (s, r) => PickResult(r);
            layoutSwitch.Changed += (s, l) => ApplyLayout(l);
            layoutSwitch.HookKeys(this);
            ShowPage(false);
            return grid;
        }

        /// <summary>Plan: the panel folded. Split: both. Results: the panel takes the window, on its Results page, every column.</summary>
        private void ApplyLayout(PanelLayout l)
        {
            if (planColumn == null) return;
            if (planColumn.ActualWidth > 0 && sideColumn.ActualWidth > 0) sideWidth = new GridLength(sideColumn.ActualWidth); // the bar's place, kept
            bool plan = l != PanelLayout.Results, data = l != PanelLayout.Plan;
            planHost.Visibility = plan ? Visibility.Visible : Visibility.Collapsed;
            sideHost.Visibility = data ? Visibility.Visible : Visibility.Collapsed;
            sideSplitter.Visibility = plan && data ? Visibility.Visible : Visibility.Collapsed;
            planColumn.Width = plan ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            sideColumn.Width = !data ? new GridLength(0) : plan ? sideWidth : new GridLength(1, GridUnitType.Star);
            resultsGrid.Wide = l == PanelLayout.Results;
            if (l == PanelLayout.Results) ShowPage(true);
            Log.Info("Layout", l.ToString());
            if (plan) sketch.Refresh();
        }

        /// <summary>The panel's page: the selection, or the results grid (filled when it is first shown after a change).</summary>
        private void ShowPage(bool results)
        {
            resultsShown = results;
            selectionPage.IsChecked = !results;
            resultsPage.IsChecked = results;
            sideScroll.Visibility = results ? Visibility.Collapsed : Visibility.Visible;
            resultsGrid.Visibility = results ? Visibility.Visible : Visibility.Collapsed;
            if (results) RefreshResults();
        }

        /// <summary>The results again when shown and the loads or the building changed since (the checks run every combination: not on every change).</summary>
        private void RefreshResults()
        {
            if (!resultsShown || resultsFilled == resultsStamp) return;
            resultsFilled = resultsStamp;
            try { resultsGrid.Show(ResultTables()); resultsGrid.Reveal(sketch.Selection); }
            catch (Exception ex) { Log.Warning("Results", "The results grid could not be filled.", ex); }
        }

        private List<ResultTable> ResultTables()
        {
            var list = new List<ResultTable>();
            if (string.IsNullOrEmpty(path) || loadPath == null || !loadPath.Calculated) return list; // the red bar says why
            var s = LoadSection.Read(B);
            var areas = WoodFraming.JoistCheck.Run(B, s, loadPath, windCases, cladding);
            var beams = WoodFraming.BeamCheck.Run(B, s, loadPath, uplift, lateral);
            list.AddRange(WoodFraming.Wpf.JoistCheckView.Tables(areas.Concat(beams.Select(x => x.AsArea())).ToList()));
            list.Add(WallTable());
            return list;
        }

        /// <summary>The walls' top loads at each level (no check here: their state is the shear walls' and the foundation's).</summary>
        private ResultTable WallTable()
        {
            var t = new ResultTable("Walls") { Tip = "Each bearing wall's top load at each level (plf, service)" };
            string N(double v) => v.ToString("N0", CultureInfo.InvariantCulture);
            GravityLoadPathResultRow R(ResultRow r) => (GravityLoadPathResultRow)r.Tag;
            t.Columns.Add(new ResultColumn("Level", r => R(r).Level, width: 80, shownAtFirst: true));
            t.Columns.Add(new ResultColumn("D", r => N(R(r).Load.Dead), r => R(r).Load.Dead, 60, true));
            t.Columns.Add(new ResultColumn("L", r => N(R(r).Load.Live), r => R(r).Load.Live, 60, true));
            t.Columns.Add(new ResultColumn("Lr", r => N(R(r).Load.RoofLive), r => R(r).Load.RoofLive, 60));
            t.Columns.Add(new ResultColumn("S", r => N(R(r).Load.Snow), r => R(r).Load.Snow, 60));
            t.Columns.Add(new ResultColumn("By hand", r => R(r).Entered ? "yes" : "", width: 60));
            t.Columns.Add(new ResultColumn("Point loads", r => R(r).Points.ToString(), r => R(r).Points, 70));
            foreach (var lv in B.LevelsBottomUp.Where(l => l.Elevation > 0))
                foreach (var w in B.WallsUnder(lv))
                {
                    if (!loadPath.TryGetValue(GravityLoadPath.Key(w.Id, lv.Id), out var r) || r.Load.IsEmpty) continue;
                    t.Rows.Add(new ResultRow
                    {
                        Ids = { w.Id }, LevelId = lv.Id, Mark = w.Id, Health = sketch.HealthOf?.Invoke(w.Id),
                        Tag = new GravityLoadPathResultRow { Level = lv.Name, Load = r.Load, Entered = r.Entered, Points = r.Points.Count },
                    });
                }
            return t;
        }

        private sealed class GravityLoadPathResultRow
        {
            public string Level;
            public GravityLoad Load;
            public bool Entered;
            public int Points;
        }

        /// <summary>A row picked: its level on the Loads plan, its member selected.</summary>
        private void PickResult(ResultRow r)
        {
            if (r == null || B == null) return;
            var ids = r.Ids.Where(id => B.Find(id) != null).ToList();
            if (ids.Count == 0) { Say($"{r.Mark}: not on the plan."); return; }
            if (mode != Mode.Loads) SetMode(Mode.Loads);
            if (r.LevelId != null && B.Level(r.LevelId) != null) { loadsLevelId = r.LevelId; sketch.ShowLevel(r.LevelId); UpdateLevelBar(); }
            sketch.Select(ids);
            Say($"{r.Mark} selected on {B.Level(r.LevelId)?.Name}.");
        }
    }
}
