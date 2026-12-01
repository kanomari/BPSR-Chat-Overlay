using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BPSRChatOverlay.Config;
using BPSRChatOverlay.Models;

namespace BPSRChatOverlay;

public partial class SettingsWindow
{
    private const string StatusMonitorDragFormat = "BPSRChatOverlay.StatusMonitorItem";
    private static readonly IReadOnlyDictionary<int, string> StatusMonitorLabels =
        StatusMonitorItem.Items.ToDictionary(item => (int)item.Attribute, item => item.Label);

    private StatusMonitorSettings _statusMonitorDraft = new();
    private Border? _statusMonitorPressedItem;
    private Point _statusMonitorDragStart;
    private StatusMonitorDrag? _activeStatusMonitorDrag;

    internal bool StatusMonitorPositionResetRequested { get; private set; }

    private void InitializeStatusMonitorSettings(StatusMonitorSettings settings)
    {
        _statusMonitorDraft = settings.Clone();
        StatusMonitorEnabledCheckBox.IsChecked = _statusMonitorDraft.Enabled;
        StatusMonitorColumnsComboBox.SelectedIndex = _statusMonitorDraft.Columns - 1;
        StatusMonitorOpacitySlider.Value = _statusMonitorDraft.BackgroundOpacity;
        StatusMonitorShadowCheckBox.IsChecked = _statusMonitorDraft.TextShadow;
        StatusMonitorHighlightCheckBox.IsChecked = _statusMonitorDraft.HighlightChanges;
        StatusMonitorColumnsComboBox.SelectionChanged += StatusMonitorColumns_SelectionChanged;
        RefreshStatusMonitorPlacement();
    }

    private StatusMonitorSettings ReadStatusMonitorSettings()
    {
        var settings = _statusMonitorDraft.Clone();
        settings.Enabled = StatusMonitorEnabledCheckBox.IsChecked == true;
        settings.BackgroundOpacity = StatusMonitorOpacitySlider.Value;
        settings.TextShadow = StatusMonitorShadowCheckBox.IsChecked == true;
        settings.HighlightChanges = StatusMonitorHighlightCheckBox.IsChecked == true;
        return settings;
    }

    private void StatusMonitorColumns_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int selected = StatusMonitorColumnsComboBox.SelectedIndex;
        if (selected is 0 or 1)
        {
            _statusMonitorDraft.Columns = selected + 1;
            RefreshStatusMonitorPlacement();
        }
    }

    private void RefreshStatusMonitorPlacement()
    {
        _statusMonitorPressedItem = null;
        StatusMonitorSlotsGrid.Columns = _statusMonitorDraft.Columns;
        StatusMonitorSlotsGrid.Children.Clear();
        StatusMonitorUnplacedItems.Children.Clear();

        int?[] slots = _statusMonitorDraft.Slots;
        for (int i = 0; i < slots.Length; i++)
        {
            int? id = slots[i];
            string label = id is int itemId ? StatusMonitorLabels[itemId] : "空欄";
            var slot = CreateStatusMonitorItemBorder(label, id.HasValue);
            slot.Tag = i;
            slot.AllowDrop = true;
            slot.DragOver += StatusMonitorPlacement_DragOver;
            slot.Drop += StatusMonitorPlacement_Drop;
            if (id is int placedId)
            {
                var labelContent = slot.Child;
                var row = new DockPanel();
                slot.Child = row;

                var remove = new Button
                {
                    Content = "×",
                    Width = 24,
                    MinHeight = 20,
                    Padding = new Thickness(0),
                    Margin = new Thickness(4, 0, 0, 0),
                    ToolTip = "配置解除",
                    Tag = i
                };
                remove.SetResourceReference(Button.BackgroundProperty, "SettingsInputBrush");
                AutomationProperties.SetName(remove, $"{label}の配置を解除");
                remove.Click += StatusMonitorRemoveItem_Click;
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);

                var dragSurface = new Border { Child = labelContent, Background = Brushes.Transparent };
                row.Children.Add(dragSurface);
                AttachStatusMonitorDrag(dragSurface, new StatusMonitorDrag(placedId, i));
            }
            StatusMonitorSlotsGrid.Children.Add(slot);
        }

        foreach (var item in StatusMonitorItem.Items)
        {
            int id = (int)item.Attribute;
            if (slots.Contains(id))
            {
                continue;
            }

            var unplaced = CreateStatusMonitorItemBorder(item.Label, true);
            AttachStatusMonitorDrag(unplaced, new StatusMonitorDrag(id, null));
            StatusMonitorUnplacedItems.Children.Add(unplaced);
        }
    }

    private static Border CreateStatusMonitorItemBorder(string label, bool occupied)
    {
        var text = new TextBlock { Text = label };
        if (!occupied)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "SettingsMutedTextBrush");
        }

        var border = new Border
        {
            Child = text,
            Margin = new Thickness(0, 0, 4, 4),
            Padding = new Thickness(8, 4, 8, 4),
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1)
        };
        border.SetResourceReference(Border.BackgroundProperty, occupied ? "SettingsHoverBrush" : "SettingsInputBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "SettingsBorderBrush");
        return border;
    }

    private void AttachStatusMonitorDrag(Border item, StatusMonitorDrag drag)
    {
        item.Cursor = Cursors.Hand;
        item.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!item.CaptureMouse())
            {
                return;
            }

            _statusMonitorPressedItem = item;
            _statusMonitorDragStart = e.GetPosition(this);
        };
        item.PreviewMouseLeftButtonUp += (_, _) => item.ReleaseMouseCapture();
        item.LostMouseCapture += (_, _) =>
        {
            if (_statusMonitorPressedItem == item)
            {
                _statusMonitorPressedItem = null;
            }
        };
        item.MouseMove += (_, e) =>
        {
            if (_statusMonitorPressedItem != item || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Vector offset = e.GetPosition(this) - _statusMonitorDragStart;
            if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            _statusMonitorPressedItem = null;
            item.ReleaseMouseCapture();
            _activeStatusMonitorDrag = drag;
            StatusMonitorSettingsPanel.AllowDrop = true;
            SettingsPageScrollViewer.PreviewDragOver += ScrollStatusMonitorDrag;
            try
            {
                DragDrop.DoDragDrop(item, new DataObject(StatusMonitorDragFormat, true), DragDropEffects.Move);
            }
            finally
            {
                SettingsPageScrollViewer.PreviewDragOver -= ScrollStatusMonitorDrag;
                StatusMonitorSettingsPanel.AllowDrop = false;
                _activeStatusMonitorDrag = null;
            }
        };
    }

    private void ScrollStatusMonitorDrag(object sender, DragEventArgs e)
    {
        const double scrollMargin = 28;
        const double scrollStep = 12;
        double y = e.GetPosition(SettingsPageScrollViewer).Y;
        double offset = SettingsPageScrollViewer.VerticalOffset;
        if (y >= 0 && y < scrollMargin)
        {
            SettingsPageScrollViewer.ScrollToVerticalOffset(offset - scrollStep);
        }
        else if (y > SettingsPageScrollViewer.ActualHeight - scrollMargin &&
                 y <= SettingsPageScrollViewer.ActualHeight)
        {
            SettingsPageScrollViewer.ScrollToVerticalOffset(offset + scrollStep);
        }
    }

    private void StatusMonitorPlacement_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = CanDropStatusMonitorItem(sender, e, out _) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void StatusMonitorPlacement_Drop(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
        if (!CanDropStatusMonitorItem(sender, e, out int? destination) ||
            _activeStatusMonitorDrag is not { } drag)
        {
            return;
        }

        int?[] slots = _statusMonitorDraft.Slots;
        int? displaced = destination is int target ? slots[target] : null;
        if (drag.SourceSlot is int source)
        {
            slots[source] = displaced;
        }
        if (destination is int index)
        {
            slots[index] = drag.ItemId;
        }

        e.Effects = DragDropEffects.Move;
        RefreshStatusMonitorPlacement();
    }

    private bool CanDropStatusMonitorItem(object sender, DragEventArgs e, out int? destination)
    {
        destination = (sender as Border)?.Tag as int?;
        if (StatusMonitorEnabledCheckBox.IsChecked != true || _activeStatusMonitorDrag is not { } drag ||
            !e.Data.GetDataPresent(StatusMonitorDragFormat, autoConvert: false) ||
            (e.AllowedEffects & DragDropEffects.Move) == 0 || destination == drag.SourceSlot ||
            (destination is null && !ReferenceEquals(sender, StatusMonitorUnplacedArea)))
        {
            return false;
        }

        int?[] slots = _statusMonitorDraft.Slots;
        return drag.SourceSlot is int source ? slots[source] == drag.ItemId : !slots.Contains(drag.ItemId);
    }

    private void StatusMonitorRemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int index })
        {
            _statusMonitorDraft.Slots[index] = null;
            RefreshStatusMonitorPlacement();
        }
    }

    private void StatusMonitorClearLayout_Click(object sender, RoutedEventArgs e)
    {
        Array.Clear(_statusMonitorDraft.Slots);
        RefreshStatusMonitorPlacement();
    }

    private void StatusMonitorResetLayout_Click(object sender, RoutedEventArgs e)
    {
        _statusMonitorDraft.Slots = new StatusMonitorSettings().Slots;
        RefreshStatusMonitorPlacement();
    }

    private void StatusMonitorResetPosition_Click(object sender, RoutedEventArgs e)
    {
        _statusMonitorDraft.LeftPixels = _statusMonitorDraft.TopPixels = null;
        StatusMonitorPositionResetRequested = true;
        StatusMonitorResetPositionButton.IsEnabled = false;
    }

    private void StatusMonitorResetScale_Click(object sender, RoutedEventArgs e)
    {
        _statusMonitorDraft.Scale = new StatusMonitorSettings().Scale;
        StatusMonitorResetScaleButton.IsEnabled = false;
    }

    private sealed record StatusMonitorDrag(int ItemId, int? SourceSlot);
}
