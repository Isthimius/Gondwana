using System.Drawing;
using System.Numerics;
using System.Reflection;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Sprites;
using Gondwana.Input.Keyboard;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Timers;
using Gondwana.Widgets;
using Gondwana.Widgets.Controls;
using Gondwana.Widgets.Dialogs;
using Gondwana.Widgets.Hud;

namespace Gondwana.Tests.Widgets;

/// <summary>
/// Contains regression tests for widgets.
/// </summary>
[Collection("SpriteManager")]
public sealed class WidgetsTests : IDisposable
{
    private readonly List<Sprite> _sprites = [];

    /// <summary>
    /// Verifies check box widget toggle changes state and raises event.
    /// </summary>
    [Fact]
    public void CheckBoxWidget_ToggleChangesStateAndRaisesEvent()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var checkBox = new CheckBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                180,
                28),
            "Music");

        bool? changedTo = null;
        checkBox.CheckedChanged += value => changedTo = value;

        checkBox.Toggle();

        Assert.True(checkBox.IsChecked);
        Assert.True(checkBox.Mark.Visible);
        Assert.Equal(true, changedTo);
    }

    /// <summary>
    /// Verifies radio button widget group maintains single selection.
    /// </summary>
    [Fact]
    public void RadioButtonWidget_GroupMaintainsSingleSelection()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);
        var group = new RadioButtonGroup();

        using var first = new RadioButtonWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                180,
                28),
            "Windowed",
            group,
            isSelected: true);

        using var second = new RadioButtonWidget(
            host,
            view,
            new Rectangle(
                10,
                52,
                180,
                28),
            "Fullscreen",
            group);

        second.Select();

        Assert.False(first.IsSelected);
        Assert.True(second.IsSelected);
        Assert.Same(second, group.SelectedButton);
    }

    /// <summary>
    /// Verifies list box widget selection scrolls into view and honors item height.
    /// </summary>
    [Fact]
    public void ListBoxWidget_SelectionScrollsIntoViewAndHonorsItemHeight()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var listBox = new ListBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                180,
                64),
            ["One", "Two", "Three", "Four", "Five", "Six"]);

        listBox.ItemHeight = 20;
        listBox.SelectedIndex = 5;

        Assert.Equal(3, listBox.VisibleItemCount);
        Assert.Equal(3, listBox.TopIndex);
        Assert.Equal("Six", listBox.SelectedItem);
        Assert.Equal(20, listBox.SelectionHighlight.ScreenBounds.Height);
    }

    /// <summary>
    /// Verifies combo box widget navigation keeps drop down open until selection is committed.
    /// </summary>
    [Fact]
    public void ComboBoxWidget_NavigationKeepsDropDownOpenUntilSelectionIsCommitted()
    {
        using var host = new TestRenderSurfaceHost();

        using var router = new WidgetInputRouter(
            host,
            null,
            null,
            null);

        View view = AddView(host);
        router.Start();

        using var comboBox = new ComboBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                200,
                32),
            ["Easy", "Normal", "Hard"]);

        comboBox.OpenDropDown();
        Assert.True(comboBox.IsDropDownOpen);
        Assert.Same(comboBox.DropDown, router.FocusedWidget);

        comboBox.DropDown.SelectNext();

        Assert.Equal("Easy", comboBox.SelectedItem);
        Assert.True(comboBox.IsDropDownOpen);
        Assert.Same(comboBox.DropDown, router.FocusedWidget);

        DispatchPointerClick(
            comboBox.DropDown,
            view,
            new PointF(comboBox.DropDown.Bounds.Left + 10f, comboBox.DropDown.Bounds.Top + 36f));

        Assert.Equal("Normal", comboBox.SelectedItem);
        Assert.False(comboBox.IsDropDownOpen);
        Assert.Same(comboBox.Header, router.FocusedWidget);
    }

    /// <summary>
    /// Verifies combo box widget losing drop down focus collapses without stealing focus.
    /// </summary>
    [Fact]
    public void ComboBoxWidget_LosingDropDownFocus_CollapsesWithoutStealingFocus()
    {
        using var host = new TestRenderSurfaceHost();

        using var router = new WidgetInputRouter(
            host,
            null,
            null,
            null);

        View view = AddView(host);
        router.Start();

        using var comboBox = new ComboBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                200,
                32),
            ["Easy", "Normal", "Hard"]);

        using var otherButton = new ButtonWidget(
            host,
            view,
            new Rectangle(
                10,
                70,
                120,
                32),
            "Other");

        comboBox.Show();
        otherButton.Show();
        comboBox.OpenDropDown();

        Assert.True(comboBox.IsDropDownOpen);
        Assert.Same(comboBox.DropDown, router.FocusedWidget);

        router.Focus(otherButton);

        Assert.False(comboBox.IsDropDownOpen);
        Assert.Same(otherButton, router.FocusedWidget);
    }

    /// <summary>
    /// Verifies text box widget supports caret insertion deletion and max length.
    /// </summary>
    [Fact]
    public void TextBoxWidget_SupportsCaretInsertionDeletionAndMaxLength()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var textBox = new TextBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                220,
                32),
            text: "ac");

        textBox.CaretIndex = 1;
        textBox.InsertText("b");

        Assert.Equal("abc", textBox.Text);
        Assert.Equal(2, textBox.CaretIndex);

        textBox.Backspace();
        Assert.Equal("ac", textBox.Text);
        Assert.Equal(1, textBox.CaretIndex);

        textBox.Delete();
        Assert.Equal("a", textBox.Text);

        textBox.MaxLength = 3;
        textBox.InsertText("bcdef");
        Assert.Equal("abc", textBox.Text);
    }

    /// <summary>
    /// Verifies text box widget repeated key actions honor initial delay and repeat interval.
    /// </summary>
    [Fact]
    public void TextBoxWidget_RepeatedKeyActionsHonorInitialDelayAndRepeatInterval()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var textBox = new TextBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                220,
                32));

        Assert.Equal(1.25, textBox.InitialKeyRepeatDelaySeconds);
        Assert.Equal(0.05, textBox.RepeatedKeyIntervalSeconds);

        textBox.InitialKeyRepeatDelaySeconds = 0.5;
        textBox.RepeatedKeyIntervalSeconds = 0.25;

        // Start at a nonzero tick because zero denotes an event without a timestamp.
        static long TickAt(int elapsedMilliseconds) =>
            HighResTimer.TicksPerSecond + elapsedMilliseconds * HighResTimer.TicksPerSecond / 1000;

        DispatchKeyboard(textBox, 65, KeyAction.Pressed, tick: TickAt(0));
        Assert.Equal("a", textBox.Text);

        DispatchKeyboard(textBox, 65, KeyAction.Repeated, tick: TickAt(499));
        Assert.Equal("a", textBox.Text);

        DispatchKeyboard(textBox, 65, KeyAction.Repeated, tick: TickAt(500));
        Assert.Equal("aa", textBox.Text);

        DispatchKeyboard(textBox, 65, KeyAction.Repeated, tick: TickAt(749));
        Assert.Equal("aa", textBox.Text);

        DispatchKeyboard(textBox, 65, KeyAction.Repeated, tick: TickAt(750));
        Assert.Equal("aaa", textBox.Text);
    }

    /// <summary>
    /// Verifies key repeat still works when the keyboard router omits timestamps.
    /// </summary>
    [Fact]
    public void TextBoxWidget_RepeatsWithoutEventTimestampsWhenDelaysAreZero()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var textBox = new TextBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                220,
                32))
        {
            InitialKeyRepeatDelaySeconds = 0,
            RepeatedKeyIntervalSeconds = 0
        };

        DispatchKeyboard(textBox, 65, KeyAction.Pressed);
        DispatchKeyboard(textBox, 65, KeyAction.Repeated);
        Assert.Equal("aa", textBox.Text);
    }

    /// <summary>
    /// Verifies dialog box activate brings entire visual tree above other dialogs.
    /// </summary>
    [Fact]
    public void DialogBox_ActivateBringsEntireVisualTreeAboveOtherDialogs()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var first = new StackingTestDialog(
            host,
            view,
            new Rectangle(
                20,
                20,
                260,
                180),
            "First");

        using var second = new StackingTestDialog(
            host,
            view,
            new Rectangle(
                60,
                60,
                260,
                180),
            "Second");

        first.Show();
        first.Activate();
        int firstMaximum = first.VisualZOrders.Max();

        second.Show();
        second.Activate();

        Assert.True(second.VisualZOrders.Min() > firstMaximum);

        int secondMaximum = second.VisualZOrders.Max();
        first.Activate();

        Assert.True(first.VisualZOrders.Min() > secondMaximum);
    }

    /// <summary>
    /// Verifies conversation box updates content and raises advance request.
    /// </summary>
    [Fact]
    public void ConversationBox_UpdatesContentAndRaisesAdvanceRequest()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var conversation = new ConversationBox(
            host,
            view,
            new Rectangle(
                20,
                300,
                500,
                140),
            "Guard",
            "Halt!");

        int advances = 0;
        conversation.AdvanceRequested += () => advances++;

        conversation.SetConversation("Guard", "You may pass.");
        conversation.Advance();

        Assert.Equal("Guard", conversation.Speaker);
        Assert.Equal("You may pass.", conversation.Text);
        Assert.Equal(1, advances);
    }

    /// <summary>
    /// Verifies widget show restores state dependent child visibility.
    /// </summary>
    [Fact]
    public void WidgetShow_RestoresStateDependentChildVisibility()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);
        SceneLayer layer = AddLayer(host);
        Sprite sprite = CreateSprite(layer, new Vector2(2, 3));

        using var checkBox = new CheckBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                180,
                28),
            "Music");

        using var radioButton = new RadioButtonWidget(
            host,
            view,
            new Rectangle(
                10,
                52,
                180,
                28),
            "Windowed");

        using var listBox = new ListBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                84,
                180,
                64),
            ["One", "Two", "Three"]);

        using var conversation = new ConversationBox(
            host,
            view,
            new Rectangle(
                20,
                300,
                500,
                140),
            "Guard",
            "Halt!");

        using var nameTag = new NameTagWidget(
            host,
            sprite,
            "Merchant",
            size: new Size(100, 24));

        conversation.ShowContinueIndicator(false);
        nameTag.ShowBackground(false);

        checkBox.Hide().Show();
        radioButton.Hide().Show();
        listBox.Hide().Show();
        conversation.Hide().Show();
        nameTag.Hide().Show();

        Assert.False(checkBox.Mark.Visible);
        Assert.False(radioButton.Dot.Visible);
        Assert.False(listBox.SelectionHighlight.Visible);
        Assert.False(conversation.ContinueIndicator.Visible);
        Assert.False(nameTag.Background.Visible);
    }

    /// <summary>
    /// Verifies text box widget null character resolver suppresses printable input.
    /// </summary>
    [Fact]
    public void TextBoxWidget_NullCharacterResolverSuppressesPrintableInput()
    {
        using var host = new TestRenderSurfaceHost();
        View view = AddView(host);

        using var textBox = new TextBoxWidget(
            host,
            view,
            new Rectangle(
                10,
                20,
                220,
                32),
            text: "ab");

        textBox.CharacterResolver = null!;

        DispatchKeyboard(textBox, 65);

        Assert.Equal("ab", textBox.Text);
    }

    /// <summary>
    /// Verifies name tag widget follows sprite visual bounds changes.
    /// </summary>
    [Fact]
    public void NameTagWidget_FollowsSpriteVisualBoundsChanges()
    {
        using var host = new TestRenderSurfaceHost();
        SceneLayer layer = AddLayer(host);
        Sprite sprite = CreateSprite(layer, new Vector2(2, 3));

        using var nameTag = new NameTagWidget(
            host,
            sprite,
            "Merchant",
            size: new Size(100, 24));

        Rectangle before = nameTag.BoundsWorld;

        sprite.NudgeY = 10;

        Assert.NotEqual(before.Location, nameTag.BoundsWorld.Location);

        Assert.Equal(
            sprite.DrawLocationWorld.Top - 24 - 6,
            nameTag.BoundsWorld.Top);
    }

    /// <summary>
    /// Verifies name tag widget follows sprite and updates text.
    /// </summary>
    [Fact]
    public void NameTagWidget_FollowsSpriteAndUpdatesText()
    {
        using var host = new TestRenderSurfaceHost();
        SceneLayer layer = AddLayer(host);
        Sprite sprite = CreateSprite(layer, new Vector2(2, 3));

        using var nameTag = new NameTagWidget(
            host,
            sprite,
            "Merchant",
            size: new Size(100, 24));

        Rectangle before = nameTag.BoundsWorld;
        nameTag.SetText("Shopkeeper");
        sprite.SetPosition(new Vector2(5, 6));

        Assert.Equal("Shopkeeper", nameTag.Text);
        Assert.NotEqual(before.Location, nameTag.BoundsWorld.Location);

        Assert.Equal(
            sprite.DrawLocationWorld.Left + (sprite.DrawLocationWorld.Width - 100) / 2,
            nameTag.BoundsWorld.Left);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (Sprite sprite in _sprites)
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    private static View AddView(TestRenderSurfaceHost host)
    {
        var bounds = new Rectangle(
            0,
            0,
            640,
            480);

        int zOrder = host.ViewManager.Views.Count;

        host.ViewManager.AddView(bounds, zOrder: zOrder);

        return host.ViewManager.Views.Single(view =>
            view.ZOrder == zOrder &&
            view.Viewport.TargetRectPx == bounds);
    }

    private static SceneLayer AddLayer(TestRenderSurfaceHost host)
    {
        return host.Scene.AddLayer(
            columnCount: 10,
            rowCount: 10,
            width: 64,
            height: 64,
            zOrder: 0,
            parallax: 1f,
            coordinateSystem: CoordinateSystemTypes.Orthogonal);
    }

    private Sprite CreateSprite(SceneLayer layer, Vector2 position)
    {
        Sprite sprite = SpriteManager.Instance.CreateSprite(layer, default);
        sprite.RenderSize = new Size(64, 64);
        sprite.SetPosition(position);
        _sprites.Add(sprite);
        return sprite;
    }

    private sealed class StackingTestDialog : DialogBox
    {
        internal StackingTestDialog(
            RenderSurfaceHostBase host,
            View view,
            Rectangle bounds,
            string title)
            : base(
                host,
                view,
                bounds,
                title,
                showCloseButton: false)
        {
            ContentButton = new ButtonWidget(
                    host,
                    view,
                    new Rectangle(
                        bounds.Left + 20,
                        bounds.Top + 60,
                        120,
                        32),
                    "Content")
                .SetButtonZOrder(10_100);

            Add(ContentButton);
        }

        internal ButtonWidget ContentButton { get; }

        internal int[] VisualZOrders =>
        [
            Panel.ZOrder,
            TitleBar.ZOrder,
            TitleText.ZOrder,
            ContentButton.Background.ZOrder,
            ContentButton.Label.ZOrder
        ];
    }

    private static void DispatchKeyboard(
        WidgetBase widget,
        int key,
        KeyAction keyAction = KeyAction.Pressed,
        KeyboardModifierState modifiers = KeyboardModifierState.None,
        long tick = 0)
    {
        typeof(WidgetBase)
            .GetMethod("DispatchKeyboardInput", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(
                widget,
                [
                    new WidgetKeyboardEventArgs(
                        widget,
                        key,
                        keyAction,
                        modifiers,
                        tick)
                ]);
    }

    private static void DispatchPointerClick(
        WidgetBase widget,
        View view,
        PointF screenPositionPx,
        WidgetPointerButtonEnum button = WidgetPointerButtonEnum.Left)
    {
        typeof(WidgetBase)
            .GetMethod("DispatchPointerClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(
                widget,
                [
                    new WidgetPointerEventArgs(
                        widget,
                        view,
                        screenPositionPx,
                        button,
                        clickCount: 1)
                ]);
    }
}
