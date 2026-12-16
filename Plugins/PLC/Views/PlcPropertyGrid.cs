using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Plugins.PLC;

/// <summary>属性表样式编辑器：分组标题 + 左侧属性名 + 右侧值，用于替代 WinForms PropertyGrid 的布局。</summary>
internal sealed class PlcPropertyGrid : Border
{
    private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(0xD6, 0xDE, 0xE8));
    private static readonly Brush HeaderBrush = new SolidColorBrush(Color.FromRgb(0xEE, 0xF2, 0xF7));
    private static readonly Brush FocusBrush = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

    private readonly StackPanel _root = new();
    private readonly Stack<StackPanel> _nodeParents = new();
    private readonly HashSet<TextBox> _invalid = [];
    private readonly Action<string, string>? _describe;
    private StackPanel _current;
    private double _labelWidth = 136;
    private double _indent;

    public PlcPropertyGrid(Action<string, string>? describe = null)
    {
        _describe = describe;
        _current = _root;
        Child = _root;
        Background = Brushes.White;
        BorderBrush = LineBrush;
        BorderThickness = new Thickness(1);
    }

    public double LabelWidth
    {
        get => _labelWidth;
        set => _labelWidth = Math.Max(60, value);
    }

    public bool IsValid => _invalid.Count == 0;

    public void Group(string title)
    {
        var panel = new StackPanel();
        var arrow = new TextBlock { Text = "▾", Width = 14, VerticalAlignment = VerticalAlignment.Center };
        var header = new Border
        {
            Background = HeaderBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(6, 4, 6, 4),
            Cursor = Cursors.Hand,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    arrow,
                    new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        header.MouseLeftButtonDown += (_, _) =>
        {
            panel.Visibility = panel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            arrow.Text = panel.Visibility == Visibility.Visible ? "▾" : "▸";
        };
        _root.Children.Add(header);
        _root.Children.Add(panel);
        _current = panel;
    }

    public void Text(string label, string value, Action<string> set, Func<string, bool>? check = null,
        string? description = null)
    {
        var box = new TextBox
        {
            Text = value,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        box.GotKeyboardFocus += (_, _) =>
        {
            if (!_invalid.Contains(box))
                box.BorderBrush = FocusBrush;
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            if (!_invalid.Contains(box))
                box.BorderBrush = Brushes.Transparent;
        };
        box.TextChanged += (_, _) =>
        {
            if (check == null || check(box.Text))
            {
                _invalid.Remove(box);
                box.BorderBrush = box.IsKeyboardFocused ? FocusBrush : Brushes.Transparent;
                set(box.Text);
            }
            else
            {
                _invalid.Add(box);
                box.BorderBrush = Brushes.IndianRed;
            }
        };
        AddRow(label, box, description);
    }

    public void Integer(string label, int value, Action<int> set, string? description = null,
        Func<int, bool>? check = null) =>
        Text(label, value.ToString(CultureInfo.InvariantCulture),
            text => set(int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture)),
            text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
                    (check?.Invoke(parsed) ?? true),
            description);

    public void Check(string label, bool value, Action<bool> set, string? description = null)
    {
        var control = new CheckBox
        {
            IsChecked = value,
            Content = value ? "True" : "False",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 3, 0, 3)
        };
        control.Checked += (_, _) =>
        {
            control.Content = "True";
            set(true);
        };
        control.Unchecked += (_, _) =>
        {
            control.Content = "False";
            set(false);
        };
        AddRow(label, control, description);
    }

    public void Choice<T>(string label, IEnumerable<T> values, T selected, Action<T> set,
        string? description = null)
    {
        var control = new ComboBox
        {
            ItemsSource = values.ToArray(),
            SelectedItem = selected,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Padding = new Thickness(2, 1, 0, 1),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        control.GotKeyboardFocus += (_, _) => control.BorderBrush = FocusBrush;
        control.LostKeyboardFocus += (_, _) => control.BorderBrush = Brushes.Transparent;
        control.SelectionChanged += (_, _) =>
        {
            if (control.SelectedItem is T item)
                set(item);
        };
        AddRow(label, control, description);
    }

    /// <summary>插入一个可折叠的子节点行，后续 AddRow 会缩进到该节点下，直到调用 EndNode。</summary>
    public void BeginNode(string label, string value, Action<string> set, string? description, bool expanded = true)
    {
        var children = new StackPanel { Visibility = expanded ? Visibility.Visible : Visibility.Collapsed };
        var arrow = new TextBlock
        {
            Text = expanded ? "▾" : "▸",
            Width = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        var arrowHost = new Border
        {
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Padding = new Thickness(1, 2, 4, 2),
            Child = arrow
        };
        arrowHost.MouseLeftButtonDown += (_, e) =>
        {
            children.Visibility = children.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            arrow.Text = children.Visibility == Visibility.Visible ? "▾" : "▸";
            e.Handled = true;
        };

        var labelText = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var labelCell = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 1, 1),
            Padding = new Thickness(4 + _indent, 0, 4, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { arrowHost, labelText }
            }
        };

        var box = new TextBox
        {
            Text = value,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        box.GotKeyboardFocus += (_, _) => box.BorderBrush = FocusBrush;
        box.LostKeyboardFocus += (_, _) => box.BorderBrush = Brushes.Transparent;
        box.TextChanged += (_, _) => set(box.Text);
        AutomationProperties.SetName(box, label);

        var valueCell = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = box
        };
        var row = BuildRow(labelCell, valueCell, label, description);
        _current.Children.Add(row);
        _current.Children.Add(children);
        _nodeParents.Push(_current);
        _current = children;
        _indent += 16;
    }

    public void EndNode()
    {
        if (_nodeParents.Count == 0)
            return;
        _current = _nodeParents.Pop();
        _indent = Math.Max(0, _indent - 16);
    }

    private void AddRow(string label, FrameworkElement editor, string? description)
    {
        AutomationProperties.SetName(editor, label);
        var labelCell = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 1, 1),
            Padding = new Thickness(8 + _indent, 0, 4, 0),
            Child = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };
        var valueCell = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = editor
        };
        _current.Children.Add(BuildRow(labelCell, valueCell, label, description));
    }

    private Grid BuildRow(FrameworkElement labelCell, FrameworkElement valueCell, string label, string? description)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_labelWidth + _indent) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(labelCell);
        Grid.SetColumn(valueCell, 1);
        row.Children.Add(valueCell);
        row.PreviewMouseDown += (_, _) => _describe?.Invoke(label, description ?? "");
        valueCell.GotKeyboardFocus += (_, _) => _describe?.Invoke(label, description ?? "");
        return row;
    }
}
