using Adamantium.ECS;
using Adamantium.Fonts;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>A tree of controls in one entity: measured and placed by its containers, copied with its entity, its changes
/// the entity's.</summary>
[TestFixture]
public class ControlTreeTests
{
    // Measures at 100%, with no fonts and no assets: a bar measures, a text does not.
    private sealed class Layout : ILayoutContext
    {
        public float Scale => 1;

        public IAssetService Assets => null;

        public Typeface TypefaceOf(string family) => null;
    }

    private static readonly SizeF Unbounded = new(float.PositiveInfinity, float.PositiveInfinity);

    [Test]
    public void APanel_StandsItsChildrenOneAboveAnother_WithItsSpacing()
    {
        var top = new ProgressBar();
        var bottom = new ProgressBar { Width = 50 };
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(top);
        panel.Children.Add(bottom);

        panel.Measure(Unbounded, new Layout());
        panel.Arrange(new RectangleF(10, 20, panel.DesiredSize.Width, panel.DesiredSize.Height));

        Assert.Multiple(() =>
        {
            Assert.That(panel.DesiredSize, Is.EqualTo(new SizeF(112, 20)));
            Assert.That(top.Bounds, Is.EqualTo(new RectangleF(10, 20, 112, 8)));
            Assert.That(bottom.Bounds, Is.EqualTo(new RectangleF(41, 32, 50, 8)), "centered across, 4 below");
        });
    }

    [Test]
    public void AChildNotEnabled_TakesNoRoom_NorAGap()
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new ProgressBar());
        panel.Children.Add(new ProgressBar { IsEnabled = false });
        panel.Children.Add(new ProgressBar());

        panel.Measure(Unbounded, new Layout());

        Assert.That(panel.DesiredSize, Is.EqualTo(new SizeF(112, 20)));
    }

    [Test]
    public void AControlWithNothingToShow_TakesNoRoom_WhateverSizeItIsGiven()
    {
        var badge = new Badge { Width = 20, Height = 20, Count = 0 };

        badge.Measure(Unbounded, new Layout());

        Assert.That(badge.DesiredSize, Is.EqualTo(default(SizeF)));
    }

    [Test]
    public void ABorder_PlacesItsChildWithinItsPadding()
    {
        var bar = new ProgressBar();
        var border = new Border { Padding = new Thickness(6), Child = bar };

        border.Measure(Unbounded, new Layout());
        border.Arrange(new RectangleF(0, 0, border.DesiredSize.Width, border.DesiredSize.Height));

        Assert.Multiple(() =>
        {
            Assert.That(border.DesiredSize, Is.EqualTo(new SizeF(124, 20)));
            Assert.That(bar.Bounds, Is.EqualTo(new RectangleF(6, 6, 112, 8)));
        });
    }

    [Test]
    public void TheForeground_IsInherited_DownTheTree()
    {
        var text = new TextBlock();
        var panel = new StackPanel();
        panel.Children.Add(text);
        var border = new Border { Foreground = Colors.Yellow, Child = panel };

        Assert.That(text.Foreground, Is.EqualTo(Colors.Yellow));
    }

    [Test]
    public void AValueSetInTheTree_IsAChangeOfItsEntity()
    {
        var entity = new Entity(null, "Plated");
        var bar = new ProgressBar();
        var border = new Border { Child = bar };
        entity.AddComponent(border);
        var before = entity.ChangeCount;

        bar.Value = 0.5f;

        Assert.That(entity.ChangeCount, Is.GreaterThan(before));
    }

    [Test]
    public void ACopy_HasTheTreesValuesAndChildren_CopiedNotShared()
    {
        var bar = new ProgressBar { Value = 0.25f };
        var panel = new StackPanel { Spacing = 3 };
        panel.Children.Add(new TextBlock { Text = "Guard" });
        panel.Children.Add(bar);
        var border = new Border { Background = Colors.Blue, Child = panel };

        var copy = border.CloneTree();

        var copiedPanel = copy.VisualChildren[0];
        Assert.Multiple(() =>
        {
            Assert.That(copy.GetValue(Border.BackgroundProperty), Is.EqualTo(Colors.Blue));
            Assert.That(copiedPanel, Is.Not.SameAs(panel));
            Assert.That(copiedPanel.GetValue(StackPanel.SpacingProperty), Is.EqualTo(3f));
            Assert.That(copiedPanel.VisualChildren, Has.Count.EqualTo(2));
            Assert.That(copiedPanel.VisualChildren[0].GetValue(TextBlock.TextProperty), Is.EqualTo("Guard"));
            Assert.That(copiedPanel.VisualChildren[1].GetValue(ProgressBar.ValueProperty), Is.EqualTo(0.25f));
            Assert.That(copiedPanel.VisualChildren[1], Is.Not.SameAs(bar));
        });
    }

    [Test]
    public void ChildrenMoved_AreDrawnInTheirNewOrder()
    {
        var first = new ProgressBar();
        var second = new ProgressBar();
        var panel = new StackPanel();
        panel.Children.Add(first);
        panel.Children.Add(second);

        panel.Children.Move(1, 0);

        Assert.That(panel.VisualChildren, Is.EqualTo(new IUIComponent3D[] { second, first }));
    }
}
