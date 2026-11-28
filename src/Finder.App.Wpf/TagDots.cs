using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Finder.Core.Models;
using Finder.Core.Tags;

namespace FinderApp;

/// <summary>Farebné bodky štítkov za názvom (ako vo Finderi; viac štítkov sa prekrýva).</summary>
public sealed class TagDots : StackPanel
{
    public TagDots()
    {
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        DataContextChanged += (_, _) => Rebuild();
        Loaded += (_, _) =>
        {
            App.Tags.Changed += OnTagsChanged;
            Rebuild();
        };
        Unloaded += (_, _) => App.Tags.Changed -= OnTagsChanged;
    }

    private void OnTagsChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        Children.Clear();
        if (DataContext is not FileSystemItem item) return;
        var tags = App.Tags.GetTags(item.FullPath);
        for (var i = 0; i < tags.Count; i++) Children.Add(Dot(tags[i], overlap: i > 0));
        Visibility = tags.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public static Ellipse Dot(Tag tag, bool overlap = false, double size = 10)
    {
        var dot = new Ellipse
        {
            Width = size,
            Height = size,
            StrokeThickness = 1,
            Margin = new Thickness(overlap ? -size * 0.35 : 0, 0, 0, 0),
            ToolTip = tag.Name,
        };
        dot.SetResourceReference(Shape.FillProperty, BrushKey(tag));
        dot.SetResourceReference(Shape.StrokeProperty, "FinderContentBrush");
        return dot;
    }

    public static string BrushKey(Tag tag) => $"FinderTagColor{tag.Color}Brush";
}
