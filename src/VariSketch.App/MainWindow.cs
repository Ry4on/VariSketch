using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using VariSketch.Core;

namespace VariSketch.App
{
    public sealed class MainWindow : Window
    {
        private readonly SketchDocument document = new SketchDocument();
        private readonly SketchCanvas canvas;
        private readonly StackPanel inspector = new StackPanel();
        private readonly TextBlock status = new TextBlock(), position = new TextBlock(), stats = new TextBlock(), stateTitle = new TextBlock(), stateDetail = new TextBlock(), projectName = new TextBlock();
        private readonly ComboBox kind = new ComboBox(), first = new ComboBox(), second = new ComboBox();
        private readonly TextBlock firstLabel = new TextBlock(), secondLabel = new TextBlock(), valueLabel = new TextBlock();
        private readonly TextBox value = new TextBox { Text = "50" };
        private readonly TextBox dimensionValue = new TextBox { Text = "—", IsEnabled = false };
        private readonly ListBox constraints = new ListBox();
        private readonly Button selectTool, pointTool, lineTool, undoButton, redoButton;
        private string filePath;
        private bool dirty, refreshing;
        private int activeConstraint;
        private static Brush B(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        private sealed class Choice
        {
            public int Id; public string Label;
            public override string ToString() { return Label; }
        }
        public MainWindow()
        {
            Title = "VariSketch — Геометрический редактор"; Width = 1440; Height = 920; MinWidth = 1120; MinHeight = 760;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = B("#F8FAFC"); FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style TargetType='Button'>
  <Setter Property='Background' Value='#EDF2F7'/><Setter Property='Foreground' Value='#334155'/><Setter Property='Padding' Value='13,9'/><Setter Property='Margin' Value='0,0,6,6'/><Setter Property='Cursor' Value='Hand'/><Setter Property='BorderThickness' Value='0'/><Setter Property='HorizontalContentAlignment' Value='Center'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='surface' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Opacity' Value='0.8'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='TextBox'><Setter Property='Padding' Value='9,7'/><Setter Property='BorderBrush' Value='#DCE4ED'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#334155'/><Setter Property='Margin' Value='0,0,0,8'/></Style>
 <Style TargetType='ComboBox'><Setter Property='Padding' Value='8,7'/><Setter Property='Margin' Value='0,0,0,8'/><Setter Property='MinHeight' Value='33'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/></Style>
 <Style TargetType='ListBoxItem'><Setter Property='Padding' Value='5,8'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/></Style>
</ResourceDictionary>"));
            canvas = new SketchCanvas(document);
            canvas.Changed = changed => { if (changed) dirty = true; Refresh(); };
            canvas.Notice = Notify;
            canvas.PositionChanged = (x, y) => { position.Text = String.Format(CultureInfo.CurrentCulture, "X  {0,8:0.00}     Y  {1,8:0.00}  мм", x, y); };
            Grid root = new Grid(); Content = root;
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(65) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(51) });
            root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(33) });

            Grid header = new Grid { Background = B("#122033") }; Put(root, header, 0, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition()); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Border { Background = B("#10AF92"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 12, 0), Child = new TextBlock { Text = "∠", FontSize = 26, Foreground = Brushes.White } });
            brand.Children.Add(new TextBlock { Text = "VariSketch", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new TextBlock { Text = "  /  ГЕОМЕТРИЧЕСКИЙ РЕДАКТОР", Foreground = B("#91A4BA"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 5, 0, 0) }); header.Children.Add(brand);
            StackPanel headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 19, 0) };
            projectName.Foreground = B("#CBD5E1"); projectName.VerticalAlignment = VerticalAlignment.Center; projectName.Margin = new Thickness(0, 0, 20, 0); headerRight.Children.Add(projectName);
            Button save = Btn("Сохранить   Ctrl+S", () => Save(false), "#10A98B", "#FFFFFF"); save.Margin = new Thickness(0); headerRight.Children.Add(save);
            Put(header, headerRight, 0, 1);

            DockPanel toolbar = new DockPanel { Background = Brushes.White, LastChildFill = true }; Put(root, toolbar, 1, 0);
            StackPanel tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 8, 0, 2) };
            undoButton = Btn("↶  Отменить", Undo); redoButton = Btn("↷  Повторить", Redo); tools.Children.Add(undoButton); tools.Children.Add(redoButton);
            tools.Children.Add(Btn("Удалить", DeleteSelection)); tools.Children.Add(new Border { Width = 1, Background = B("#E2E8F0"), Margin = new Thickness(8, 3, 15, 9) });
            CheckBox snap = new CheckBox { Content = "Сетка 10 мм", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 7), Foreground = B("#64748B") };
            snap.Checked += (s, e) => canvas.Snap = true; snap.Unchecked += (s, e) => canvas.Snap = false; tools.Children.Add(snap);
            tools.Children.Add(Btn("−", () => canvas.Zoom(1 / 1.2, new Point(canvas.ActualWidth / 2, canvas.ActualHeight / 2))));
            tools.Children.Add(Btn("+", () => canvas.Zoom(1.2, new Point(canvas.ActualWidth / 2, canvas.ActualHeight / 2))));
            tools.Children.Add(Btn("Вписать   F", () => canvas.Fit())); toolbar.Children.Add(tools);
            Button help = Btn("?  Справка", Help); help.Margin = new Thickness(8, 8, 12, 8); help.HorizontalAlignment = HorizontalAlignment.Right; toolbar.Children.Add(help);

            Grid body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) }); body.ColumnDefinitions.Add(new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(326) }); Put(root, body, 2, 0);
            DockPanel sidebar = new DockPanel { Background = B("#192A40"), LastChildFill = true }; Put(body, sidebar, 0, 0);
            StackPanel sideFoot = new StackPanel { Margin = new Thickness(18, 8, 16, 17) };
            sideFoot.Children.Add(Txt("АНАЛИТИЧЕСКОЕ ЯДРО", 9, "#8CA2BA")); sideFoot.Children.Add(Txt("9 типов ограничений", 12, "#B6C6D9"));
            sideFoot.Children.Add(Txt("Локальный эскиз · Windows", 10, "#708AA5")); DockPanel.SetDock(sideFoot, Dock.Bottom); sidebar.Children.Add(sideFoot);
            StackPanel side = new StackPanel { Margin = new Thickness(12, 22, 12, 0) }; sidebar.Children.Add(side);
            side.Children.Add(Label("ИНСТРУМЕНТЫ", "#7F97B2"));
            selectTool = SideBtn("↖   Выбор                V", () => SetTool(DrawTool.Select)); pointTool = SideBtn("•   Точка                  T", () => SetTool(DrawTool.Point)); lineTool = SideBtn("╱   Отрезок              L", () => SetTool(DrawTool.Segment));
            side.Children.Add(selectTool); side.Children.Add(pointTool); side.Children.Add(lineTool);
            side.Children.Add(new Border { Height = 1, Background = B("#2C4059"), Margin = new Thickness(5, 20, 5, 18) });
            side.Children.Add(Label("БЫСТРЫЕ СВЯЗИ", "#7F97B2"));
            side.Children.Add(SideBtn("H   Горизонтальность", () => Quick(ConstraintKind.Horizontal)));
            side.Children.Add(SideBtn("V   Вертикальность", () => Quick(ConstraintKind.Vertical)));
            side.Children.Add(SideBtn("▣   Фиксация точки", () => Quick(ConstraintKind.Fixed)));
            side.Children.Add(new Border { Height = 1, Background = B("#2C4059"), Margin = new Thickness(5, 20, 5, 18) });
            side.Children.Add(Label("ПРОЕКТ", "#7F97B2"));
            side.Children.Add(SideBtn("+   Новый эскиз", New)); side.Children.Add(SideBtn("↗   Открыть файл", Open));
            side.Children.Add(SideBtn("◇   Пример: рамка", LoadDemo)); side.Children.Add(SideBtn("↓   Сохранить как…", () => Save(true)));
            Put(body, canvas, 0, 1);
            ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = Brushes.White, Content = inspector };
            inspector.Margin = new Thickness(19, 21, 19, 22); Put(body, new Border { BorderBrush = B("#DEE5ED"), BorderThickness = new Thickness(1, 0, 0, 0), Child = scroll }, 0, 2);
            inspector.Children.Add(Txt("Параметры эскиза", 19, "#25364B")); inspector.Children.Add(Txt("Геометрия и система ограничений", 11, "#94A3B8"));
            StackPanel solveCard = new StackPanel(); stateTitle.FontSize = 13; stateTitle.FontWeight = FontWeights.SemiBold; stateTitle.Foreground = B("#00856D"); stateDetail.FontSize = 11; stateDetail.TextWrapping = TextWrapping.Wrap; stateDetail.Foreground = B("#5F8178"); stateDetail.Margin = new Thickness(0, 5, 0, 0); solveCard.Children.Add(stateTitle); solveCard.Children.Add(stateDetail);
            inspector.Children.Add(new Border { Background = B("#EAF7F2"), CornerRadius = new CornerRadius(7), Padding = new Thickness(13), Margin = new Thickness(0, 17, 0, 12), Child = solveCard });
            stats.Foreground = B("#6B8096"); stats.FontSize = 11; inspector.Children.Add(stats);
            inspector.Children.Add(Separator());
            inspector.Children.Add(Label("ВЫБРАННЫЕ ОБЪЕКТЫ", "#7B8DA2"));
            selectionPanel = new StackPanel(); inspector.Children.Add(selectionPanel);
            inspector.Children.Add(Separator()); inspector.Children.Add(Label("ДОБАВИТЬ ОГРАНИЧЕНИЕ", "#7B8DA2"));
            for (int i = 0; i < Constraint.Names.Length; i++) kind.Items.Add(Constraint.Names[i]);
            kind.SelectedIndex = 0; kind.SelectionChanged += (s, e) => { if (!refreshing) { PopulateReferences(); RefreshValue(); } }; inspector.Children.Add(kind);
            firstLabel.Foreground = secondLabel.Foreground = valueLabel.Foreground = B("#71849A"); firstLabel.FontSize = secondLabel.FontSize = valueLabel.FontSize = 11;
            inspector.Children.Add(firstLabel); inspector.Children.Add(first); inspector.Children.Add(secondLabel); inspector.Children.Add(second); inspector.Children.Add(valueLabel); inspector.Children.Add(value);
            Button apply = Btn("+  Применить ограничение", AddConstraint, "#0C9E82", "#FFFFFF"); apply.Margin = new Thickness(0, 1, 0, 0); inspector.Children.Add(apply);
            inspector.Children.Add(Separator()); constraintTitle = Label("ОГРАНИЧЕНИЯ", "#7B8DA2"); inspector.Children.Add(constraintTitle);
            constraints.BorderThickness = new Thickness(0); constraints.Background = Brushes.Transparent; constraints.MaxHeight = 255; constraints.MinHeight = 35; constraints.FontSize = 11;
            constraints.ItemTemplate = (DataTemplate)XamlReader.Parse(@"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='{Binding Description}' TextWrapping='Wrap'/></DataTemplate>");
            constraints.SelectionChanged += ConstraintSelected; inspector.Children.Add(constraints);
            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; actions.Children.Add(Btn("Изменить размер", UpdateDimension)); actions.Children.Add(Btn("Снять", RemoveConstraint)); inspector.Children.Add(actions);
            inspector.Children.Add(Txt("Выберите связь в списке. Расстояние или угол можно изменить в поле выше.", 10, "#8A9CAF"));

            // Separate stable list/form/object views. Selecting a list item must not move that item
            // between mouse-down and mouse-up when the number of reference fields changes.
            inspector.Children.RemoveRange(4, inspector.Children.Count - 4);
            TabControl tabs = new TabControl { Margin = new Thickness(0, 17, 0, 0), Background = Brushes.White, BorderThickness = new Thickness(0) };
            StackPanel listPage = new StackPanel { Margin = new Thickness(0, 15, 0, 0) };
            listPage.Children.Add(constraintTitle); constraints.MaxHeight = 300; listPage.Children.Add(constraints);
            listPage.Children.Add(Txt("Значение выбранного расстояния / угла", 10, "#8A9CAF")); listPage.Children.Add(dimensionValue); listPage.Children.Add(actions);
            listPage.Children.Add(Txt("Выберите размер, введите значение и нажмите «Изменить размер». Другие связи можно снять.", 11, "#8A9CAF"));
            StackPanel addPage = new StackPanel { Margin = new Thickness(0, 15, 0, 0) };
            addPage.Children.Add(Label("ДОБАВИТЬ ОГРАНИЧЕНИЕ", "#7B8DA2")); addPage.Children.Add(kind); addPage.Children.Add(firstLabel); addPage.Children.Add(first); addPage.Children.Add(secondLabel); addPage.Children.Add(second); addPage.Children.Add(valueLabel); addPage.Children.Add(value); addPage.Children.Add(apply);
            addPage.Children.Add(Txt("Объекты можно выбрать в списках или на холсте с Ctrl. Фиксация запоминает текущие координаты.", 11, "#8A9CAF"));
            StackPanel objectPage = new StackPanel { Margin = new Thickness(0, 15, 0, 0) };
            objectPage.Children.Add(Label("ВЫБРАННЫЕ ОБЪЕКТЫ", "#7B8DA2")); objectPage.Children.Add(selectionPanel);
            tabs.Items.Add(new TabItem { Header = "Связи", Padding = new Thickness(12, 8, 12, 8), Content = listPage });
            tabs.Items.Add(new TabItem { Header = "Добавить", Padding = new Thickness(12, 8, 12, 8), Content = addPage });
            tabs.Items.Add(new TabItem { Header = "Объект", Padding = new Thickness(12, 8, 12, 8), Content = objectPage }); inspector.Children.Add(tabs);

            Grid footer = new Grid { Background = Brushes.White }; footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Put(root, footer, 3, 0);
            status.Margin = new Thickness(18, 7, 0, 0); status.FontSize = 11; status.Foreground = B("#6F8297"); status.TextTrimming = TextTrimming.CharacterEllipsis; footer.Children.Add(status);
            position.Margin = new Thickness(12, 7, 19, 0); position.FontFamily = new FontFamily("Consolas"); position.FontSize = 11; position.Foreground = B("#6F8297"); Put(footer, position, 0, 1);
            PreviewKeyDown += HandleKey; Closing += (s, e) => { if (!ConfirmSave()) e.Cancel = true; };
            Loaded += (s, e) => { canvas.Fit(); canvas.Focus(); };
            document.Replace(Demo.Rectangle()); SetTool(DrawTool.Select); Refresh(); Notify("Готово. P5 можно перемещать вдоль верхней стороны. Размеры изменяются через список ограничений.", false);
        }
        private readonly StackPanel selectionPanel;
        private readonly TextBlock constraintTitle;
        private static void Put(Grid parent, UIElement child, int row, int col) { Grid.SetRow(child, row); Grid.SetColumn(child, col); parent.Children.Add(child); }
        private static TextBlock Txt(string text, double size, string color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = B(color), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
        }
        private static TextBlock Label(string text, string color) { TextBlock t = Txt(text, 10, color); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(2, 0, 0, 10); return t; }
        private static Border Separator() { return new Border { Height = 1, Background = B("#E8EDF3"), Margin = new Thickness(0, 16, 0, 16) }; }
        private static Button Btn(string text, Action action, string bg, string fg)
        {
            Button b = new Button { Content = text, Background = B(bg), Foreground = B(fg) }; b.Click += (s, e) => action(); return b;
        }
        private static Button Btn(string text, Action action) { return Btn(text, action, "#EDF2F7", "#42566D"); }
        private static Button SideBtn(string text, Action action)
        {
            Button b = Btn(text, action, "#192A40", "#C2D0E0"); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(10, 10, 6, 10); b.Margin = new Thickness(0, 0, 0, 5); b.FontSize = 12; return b;
        }
        public void Notify(string message, bool error) { status.Text = message; status.Foreground = B(error ? "#BC5A48" : "#6F8297"); }
        private void SetTool(DrawTool tool)
        {
            canvas.SetTool(tool);
            selectTool.Background = B(tool == DrawTool.Select ? "#254B5D" : "#192A40"); pointTool.Background = B(tool == DrawTool.Point ? "#254B5D" : "#192A40"); lineTool.Background = B(tool == DrawTool.Segment ? "#254B5D" : "#192A40");
        }
        private void Refresh()
        {
            if (refreshing) return; refreshing = true;
            try
            {
                Sketch s = document.Sketch; SolveResult r = document.Result;
                projectName.Text = s.Name + (dirty ? "  •" : ""); Title = "VariSketch — " + s.Name + (dirty ? " *" : "");
                stateTitle.Text = s.Points.Count == 0 ? "●  Пустой эскиз" : r.DegreesOfFreedom == 0 ? "●  Полностью определён" : "●  Свободных параметров: " + r.DegreesOfFreedom;
                stateDetail.Text = "Невязка " + r.MaxError.ToString("0.0E+0", CultureInfo.InvariantCulture) + "  ·  ранг " + r.Rank + "/" + r.Variables +
                    (r.RedundantEquations > 0 ? "\nЗависимых уравнений: " + r.RedundantEquations : "") + "\n" + r.Iterations + " ит.  /  " + r.Milliseconds.ToString("0.0") + " мс";
                stats.Text = s.Points.Count + " точек   ·   " + s.Segments.Count + " отрезков   ·   " + s.Constraints.Count + " связей";
                undoButton.IsEnabled = document.CanUndo; redoButton.IsEnabled = document.CanRedo;
                RefreshSelection(); PopulateReferences();
                int selected = activeConstraint; constraints.ItemsSource = s.Constraints.ToArray(); constraints.SelectedItem = s.Constraints.FirstOrDefault(c => c.Id == selected);
                if (constraints.SelectedItem == null) activeConstraint = 0;
                Constraint current = constraints.SelectedItem as Constraint;
                dimensionValue.IsEnabled = current != null && (current.Kind == ConstraintKind.Distance || current.Kind == ConstraintKind.Angle);
                if (!dimensionValue.IsEnabled) dimensionValue.Text = "—";
                constraintTitle.Text = "ОГРАНИЧЕНИЯ  /  " + s.Constraints.Count;
                canvas.InvalidateVisual();
            }
            finally { refreshing = false; }
        }
        private void RefreshSelection()
        {
            selectionPanel.Children.Clear(); Sketch s = document.Sketch;
            if (canvas.Selected.Points.Count == 1 && canvas.Selected.Lines.Count == 0)
            {
                SketchPoint p = s.Point(canvas.Selected.Points[0]); selectionPanel.Children.Add(Txt("Точка P" + p.Id, 13, "#344B64"));
                Grid xy = new Grid(); xy.ColumnDefinitions.Add(new ColumnDefinition()); xy.ColumnDefinitions.Add(new ColumnDefinition());
                TextBox x = new TextBox { Text = p.X.ToString("0.######"), ToolTip = "X, мм", Margin = new Thickness(0, 3, 6, 6) }, y = new TextBox { Text = p.Y.ToString("0.######"), ToolTip = "Y, мм", Margin = new Thickness(0, 3, 0, 6) };
                Put(xy, x, 0, 0); Put(xy, y, 0, 1); selectionPanel.Children.Add(Txt("X, мм                        Y, мм", 10, "#8A9CAF")); selectionPanel.Children.Add(xy);
                int id = p.Id;
                selectionPanel.Children.Add(Btn("Задать координаты", () =>
                {
                    double vx, vy;
                    if (!Number(x.Text, out vx) || !Number(y.Text, out vy) || Math.Abs(vx) > 1e6 || Math.Abs(vy) > 1e6) { Notify("Введите координаты в пределах ±1 000 000 мм.", true); return; }
                    Sketch before = document.Sketch.Copy(); string error;
                    if (document.PreviewMove(id, vx, vy, out error)) { document.CommitMove(before); dirty = true; Refresh(); Notify("Координаты пересчитаны", false); }
                    else Notify(error, true);
                }));
            }
            else if (canvas.Selected.Points.Count + canvas.Selected.Lines.Count > 0)
            {
                string text = String.Join(", ", canvas.Selected.Points.Select(id => "P" + id).Concat(canvas.Selected.Lines.Select(id => "L" + id)));
                selectionPanel.Children.Add(Txt(text, 13, "#344B64"));
                if (canvas.Selected.Lines.Count == 1) selectionPanel.Children.Add(Txt("Длина: " + s.Length(s.Line(canvas.Selected.Lines[0])).ToString("0.###") + " мм", 11, "#70859A"));
            }
            else selectionPanel.Children.Add(Txt("Выберите объекты на холсте.\nCtrl + клик добавляет объект к выбору.", 11, "#8A9CAF"));
        }
        private void PopulateReferences()
        {
            ConstraintKind k = (ConstraintKind)Math.Max(0, kind.SelectedIndex); Sketch s = document.Sketch;
            int oldA = first.SelectedItem is Choice ? ((Choice)first.SelectedItem).Id : 0, oldB = second.SelectedItem is Choice ? ((Choice)second.SelectedItem).Id : 0;
            bool aPoints = k == ConstraintKind.Coincident || k == ConstraintKind.Distance || k == ConstraintKind.Fixed || k == ConstraintKind.PointOnLine;
            bool bPoints = k == ConstraintKind.Coincident || k == ConstraintKind.Distance;
            Choice[] p = s.Points.Select(q => new Choice { Id = q.Id, Label = "P" + q.Id }).ToArray();
            Choice[] l = s.Segments.Select(q => new Choice { Id = q.Id, Label = q.ToString() }).ToArray();
            Choice[] aa = aPoints ? p : l, bb = bPoints ? p : l;
            first.ItemsSource = aa; second.ItemsSource = bb;
            int[] selectionA = (aPoints ? canvas.Selected.Points : canvas.Selected.Lines).ToArray(), selectionB = (bPoints ? canvas.Selected.Points : canvas.Selected.Lines).ToArray();
            int aid = selectionA.Length > 0 ? selectionA[0] : oldA;
            int bid = k == ConstraintKind.PointOnLine ? (selectionB.Length > 0 ? selectionB[0] : oldB) : selectionB.Length > 1 ? selectionB[1] : oldB;
            first.SelectedItem = aa.FirstOrDefault(c => c.Id == aid) ?? aa.FirstOrDefault();
            Choice selectedA = first.SelectedItem as Choice;
            second.SelectedItem = bb.FirstOrDefault(c => c.Id == bid && (k == ConstraintKind.PointOnLine || selectedA == null || c.Id != selectedA.Id)) ?? bb.FirstOrDefault(c => k == ConstraintKind.PointOnLine || selectedA == null || c.Id != selectedA.Id);
            firstLabel.Text = aPoints ? "Точка A" : "Отрезок A"; secondLabel.Text = bPoints ? "Точка B" : k == ConstraintKind.PointOnLine ? "Прямая через концы отрезка" : "Отрезок B";
            bool two = k != ConstraintKind.Fixed && k != ConstraintKind.Horizontal && k != ConstraintKind.Vertical;
            second.Visibility = secondLabel.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
            bool dimension = k == ConstraintKind.Distance || k == ConstraintKind.Angle;
            value.Visibility = valueLabel.Visibility = dimension ? Visibility.Visible : Visibility.Collapsed;
            valueLabel.Text = k == ConstraintKind.Angle ? "Угол между направлениями A→B, 0…180°" : "Расстояние, мм";
        }
        private void RefreshValue()
        {
            ConstraintKind k = (ConstraintKind)kind.SelectedIndex;
            if (k == ConstraintKind.Angle) value.Text = "45";
            if (k == ConstraintKind.Distance && first.SelectedItem is Choice && second.SelectedItem is Choice)
            {
                SketchPoint a = document.Sketch.Point(((Choice)first.SelectedItem).Id), b = document.Sketch.Point(((Choice)second.SelectedItem).Id);
                value.Text = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)).ToString("0.###");
            }
        }
        private static bool Number(string text, out double result)
        { return Double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out result) && Sketch.Finite(result); }
        private void AddConstraint()
        {
            ConstraintKind k = (ConstraintKind)kind.SelectedIndex; Choice a = first.SelectedItem as Choice, b = second.SelectedItem as Choice;
            if (a == null || (second.Visibility == Visibility.Visible && b == null)) { Notify("Сначала создайте и выберите нужные объекты.", true); return; }
            double v = 0;
            if (value.Visibility == Visibility.Visible && !Number(value.Text, out v)) { Notify("Введите конечное числовое значение.", true); return; }
            if (canvas.Edit(s => s.AddConstraint(k, a.Id, b == null ? 0 : b.Id, v))) Notify("Ограничение добавлено, геометрия пересчитана", false);
        }
        private void Quick(ConstraintKind k)
        {
            if (k == ConstraintKind.Fixed && canvas.Selected.Points.Count != 1 || k != ConstraintKind.Fixed && canvas.Selected.Lines.Count != 1)
            { Notify(k == ConstraintKind.Fixed ? "Выберите одну точку." : "Выберите один отрезок.", true); return; }
            int id = k == ConstraintKind.Fixed ? canvas.Selected.Points[0] : canvas.Selected.Lines[0]; canvas.Edit(s => s.AddConstraint(k, id, 0, 0));
        }
        private void ConstraintSelected(object sender, SelectionChangedEventArgs e)
        {
            if (refreshing) return; Constraint c = constraints.SelectedItem as Constraint; activeConstraint = c == null ? 0 : c.Id;
            if (c == null) return;
            refreshing = true;
            try
            {
                kind.SelectedIndex = (int)c.Kind; canvas.Selected.Clear();
                foreach (SketchPoint p in document.Sketch.Points) if (Sketch.UsesPoint(c, p.Id)) canvas.Selected.Points.Add(p.Id);
                foreach (Segment l in document.Sketch.Segments) if (Sketch.UsesSegment(c, l.Id)) canvas.Selected.Lines.Add(l.Id);
                PopulateReferences(); value.Text = c.Value.ToString("0.########"); dimensionValue.Text = value.Text;
                dimensionValue.IsEnabled = c.Kind == ConstraintKind.Distance || c.Kind == ConstraintKind.Angle;
                if (!dimensionValue.IsEnabled) dimensionValue.Text = "—";
                RefreshSelection(); canvas.InvalidateVisual();
            }
            finally { refreshing = false; }
        }
        private void UpdateDimension()
        {
            Constraint c = document.Sketch.Constraints.FirstOrDefault(q => q.Id == activeConstraint);
            if (c == null || c.Kind != ConstraintKind.Distance && c.Kind != ConstraintKind.Angle) { Notify("Выберите расстояние или угол в списке ограничений.", true); return; }
            double v; if (!Number(dimensionValue.Text, out v)) { Notify("Введите числовое значение.", true); return; }
            int id = c.Id; canvas.Edit(s => s.Constraints.First(q => q.Id == id).Value = v);
        }
        private void RemoveConstraint()
        {
            if (activeConstraint == 0) { Notify("Выберите ограничение в списке.", true); return; }
            int id = activeConstraint; canvas.Edit(s => s.Constraints.RemoveAll(c => c.Id == id));
        }
        private void DeleteSelection()
        {
            if (canvas.Selected.Points.Count + canvas.Selected.Lines.Count == 0) { Notify("Выберите точки или отрезки для удаления.", true); return; }
            int[] points = canvas.Selected.Points.ToArray(), lines = canvas.Selected.Lines.ToArray();
            canvas.Edit(s => { foreach (int id in lines) s.DeleteSegment(id); foreach (int id in points) s.DeletePoint(id); });
        }
        private void Undo() { document.Undo(); canvas.Selected.Clear(); dirty = true; Refresh(); Notify("Действие отменено", false); }
        private void Redo() { document.Redo(); canvas.Selected.Clear(); dirty = true; Refresh(); Notify("Действие повторено", false); }
        private bool ConfirmSave()
        {
            if (!dirty) return true;
            MessageBoxResult r = MessageBox.Show(this, "Сохранить изменения в эскизе?", "VariSketch", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false; return r != MessageBoxResult.Yes || Save(false);
        }
        private void New() { if (!ConfirmSave()) return; document.Replace(new Sketch()); filePath = null; dirty = false; canvas.Selected.Clear(); activeConstraint = 0; canvas.CancelPending(); Refresh(); canvas.Fit(); }
        private void LoadDemo() { if (!ConfirmSave()) return; document.Replace(Demo.Rectangle()); filePath = null; dirty = false; canvas.Selected.Clear(); activeConstraint = 0; canvas.CancelPending(); Refresh(); canvas.Fit(); }
        private void Open()
        {
            if (!ConfirmSave()) return;
            OpenFileDialog dialog = new OpenFileDialog { Filter = "Эскиз VariSketch (*.vsketch)|*.vsketch|JSON (*.json)|*.json", InitialDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "examples") };
            if (dialog.ShowDialog(this) == true) OpenPath(dialog.FileName);
        }
        public void OpenPath(string path)
        {
            try { document.Replace(SketchFile.Load(path)); filePath = path; dirty = false; canvas.Selected.Clear(); activeConstraint = 0; canvas.CancelPending(); Refresh(); canvas.Fit(); Notify("Открыт " + Path.GetFileName(path), false); }
            catch (Exception ex) { Notify("Не удалось открыть: " + ex.Message, true); MessageBox.Show(this, ex.Message, "Не удалось открыть эскиз", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        private bool Save(bool saveAs)
        {
            string path = filePath;
            if (saveAs || path == null)
            {
                SaveFileDialog dialog = new SaveFileDialog { Filter = "Эскиз VariSketch (*.vsketch)|*.vsketch", DefaultExt = ".vsketch", FileName = path == null ? "Sketch.vsketch" : Path.GetFileName(path) };
                if (dialog.ShowDialog(this) != true) return false; path = dialog.FileName;
            }
            try { SketchFile.Save(document.Sketch, path); filePath = path; dirty = false; Refresh(); Notify("Сохранено: " + Path.GetFileName(path), false); return true; }
            catch (Exception ex) { Notify("Ошибка сохранения: " + ex.Message, true); return false; }
        }
        private void Help()
        {
            MessageBox.Show(this,
                "V — выбор; T — точка; L — отрезок.\nОтрезок: два клика, существующие точки используются повторно.\nCtrl + клик — несколько объектов. Delete — удалить выбор.\nПеретащите точку для изменения геометрии.\nКолесо — масштаб; правая/средняя кнопка — сдвиг; F — вписать.\nEsc — отменить построение или перемещение.\n\nВкладка «Добавить»: тип и объекты → Применить.\nВкладка «Связи»: выберите связь → Снять.\nРазмер: выберите расстояние/угол → поле под списком → Изменить размер.\nВкладка «Объект»: координаты выбранной точки.\nУгол 0…180° измеряется между направлениями отрезков A→B.\nТочка на прямой может лежать за пределами отрезка.\nФиксация запоминает текущие координаты точки.\n\nCtrl+S — сохранить; Ctrl+O — открыть; Ctrl+N — новый;\nCtrl+Z / Ctrl+Y — отменить / повторить.\n\nЧисла: десятичная точка или запятая, единицы — мм.\nПри неудаче решателя сохраняется последнее корректное состояние.\nЛокальная оценка свободы: 2N − rank(J).\nИсходники формул и описание алгоритма: docs/MATH.md.",
                "VariSketch · управление", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        private void HandleKey(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && e.Key == Key.S) { Save((Keyboard.Modifiers & ModifierKeys.Shift) != 0); e.Handled = true; return; }
            if (ctrl && e.Key == Key.O) { Open(); e.Handled = true; return; }
            if (ctrl && e.Key == Key.N) { New(); e.Handled = true; return; }
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox) return;
            if (ctrl && e.Key == Key.Z) Undo(); else if (ctrl && e.Key == Key.Y) Redo();
            else if (e.Key == Key.Delete) DeleteSelection(); else if (e.Key == Key.Escape) { canvas.Escape(); Refresh(); }
            else if (!ctrl && e.Key == Key.T) SetTool(DrawTool.Point); else if (!ctrl && e.Key == Key.L) SetTool(DrawTool.Segment);
            else if (!ctrl && e.Key == Key.V) SetTool(DrawTool.Select); else if (!ctrl && e.Key == Key.F) canvas.Fit(); else return;
            e.Handled = true;
        }
    }
}
