using System.Globalization;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using BPSRChatOverlay.Config;
using BPSRChatOverlay.Hotkeys;
using BPSRChatOverlay.Managers;
using BPSRChatOverlay.Models;
using BPSRChatOverlay.Settings;
using BPSRChatOverlay.UIResources;
using BPSRChatOverlay.Updates;
using BPSR_ZDPSLib;
using Serilog;
using SharpPcap;
using SharpPcap.LibPcap;

namespace BPSRChatOverlay;

public partial class SettingsWindow : Window
{
    private const string GitHubProjectUrl =
        "https://github.com/kanomari/BPSR-Chat-Overlay";

    private readonly AppConfig _currentConfig;
    private readonly SettingsNavigationController _settingsNavigation;
    private readonly NotificationSoundPlayer _notificationTestSoundPlayer = new();
    private readonly List<CaptureDeviceOption> _captureDeviceOptions = [];
    private readonly ObservableCollection<BuildStatusRegistrationRow>
        _buildStatusRegistrationRows = [];
    private readonly List<BuildStatusRegistration>
        _buildStatusRegistrations = [];
    private readonly BuildStatusSnapshot _currentBuildStatus;
    private CancellationTokenSource? _updateCheckCancellation;
    private string _worldChatTextColor;
    private string _channelChatTextColor;
    private string _partyChatTextColor;
    private string _guildChatTextColor;
    private string _newbieChatTextColor;
    private string _talkChatTextColor;
    private string _chatBackgroundColor;
    private string _menuBackgroundColor;
    private string _mentionHighlightColor;
    private string _chatTextShadowColor;
    private string _talkHighlightBackgroundColor;
    private string _fieldBossAlarmTextColor;
    private string _fieldBossAlarmHighlightColor;
    private HotkeyGestureConfig _clickThroughHotkey =
        HotkeyGestureConfig.CreateDefaultClickThrough();
    private HotkeyGestureConfig _collapseHotkey =
        HotkeyGestureConfig.CreateDefaultCollapse();
    private HotkeyGestureConfig _fieldBossAlarmHotkey =
        HotkeyGestureConfig.CreateUnset();
    private HotkeyAction? _capturingHotkeyAction;
    private bool _updatingHotkeyControls;

    public AppConfig? SavedConfig { get; private set; }

    public SettingsWindow(
        AppConfig currentConfig,
        string? activeCaptureDeviceName = null,
        BuildStatusSnapshot? currentBuildStatus = null)
    {
        InitializeComponent();

        _currentConfig = currentConfig;
        _currentBuildStatus = currentBuildStatus ??
            new BuildStatusSnapshot(
                null,
                null,
                null,
                false,
                null,
                null,
                false);
        InitializeHotkeyControls(currentConfig.Hotkeys);
        _settingsNavigation = CreateSettingsNavigation();
        CurrentVersionTextBlock.Text =
            AppVersionProvider.CurrentVersionText;
        CheckForUpdatesOnStartupCheckBox.IsChecked =
            currentConfig.CheckForUpdatesOnStartup;
        CaptureDeviceComboBox.ItemsSource = _captureDeviceOptions;
        LoadCaptureDevices(
            activeCaptureDeviceName ?? currentConfig.CaptureDeviceName,
            true);
        _worldChatTextColor = NormalizeColorText(
            currentConfig.WorldChatTextColor,
            ChatColors.DefaultWorldChatTextColor);
        _channelChatTextColor = NormalizeColorText(
            currentConfig.ChannelChatTextColor,
            ChatColors.DefaultChannelChatTextColor);
        _partyChatTextColor = NormalizeColorText(
            currentConfig.PartyChatTextColor,
            ChatColors.DefaultPartyChatTextColor);
        _guildChatTextColor = NormalizeColorText(
            currentConfig.GuildChatTextColor,
            ChatColors.DefaultGuildChatTextColor);
        _newbieChatTextColor = NormalizeColorText(
            currentConfig.NewbieChatTextColor,
            ChatColors.DefaultNewbieChatTextColor);
        _talkChatTextColor = NormalizeColorText(
            currentConfig.TalkChatTextColor,
            ChatColors.DefaultTalkChatTextColor);
        _chatBackgroundColor = NormalizeColorText(
            currentConfig.ChatBackgroundColor,
            ChatColors.DefaultChatBackgroundColor);
        _menuBackgroundColor = NormalizeColorText(
            currentConfig.MenuBackgroundColor,
            ChatColors.DefaultMenuBackgroundColor);
        _mentionHighlightColor = NormalizeColorText(
            currentConfig.MentionHighlightColor,
            ChatColors.DefaultMentionHighlightColor);
        _chatTextShadowColor = NormalizeColorText(
            currentConfig.ChatTextShadowColor,
            ChatColors.DefaultChatTextShadowColor);
        _talkHighlightBackgroundColor = NormalizeColorText(
            currentConfig.TalkHighlightBackgroundColor,
            ChatColors.DefaultTalkHighlightColor);
        _fieldBossAlarmTextColor = NormalizeColorText(
            currentConfig.FieldBossAlarmTextColor,
            ChatColors.DefaultFieldBossAlarmTextColor);
        _fieldBossAlarmHighlightColor = NormalizeColorText(
            currentConfig.FieldBossAlarmHighlightColor,
            ChatColors.DefaultFieldBossAlarmHighlightColor);

        FontSizeTextBox.Text =
            currentConfig.FontSize.ToString(CultureInfo.CurrentCulture);
        InitializeChatFontChoices(currentConfig.ChatFontFamily);
        TimeColumnWidthTextBox.Text =
            currentConfig.TimeColumnWidth.ToString(CultureInfo.CurrentCulture);
        SenderNameColumnWidthTextBox.Text =
            currentConfig.SenderNameColumnWidth.ToString(
                CultureInfo.CurrentCulture);
        BackgroundOpacityTextBox.Text =
            currentConfig.BackgroundOpacity.ToString(CultureInfo.CurrentCulture);
        TextOpacityTextBox.Text =
            currentConfig.TextOpacity.ToString(CultureInfo.CurrentCulture);
        MenuBackgroundOpacityTextBox.Text =
            currentConfig.MenuBackgroundOpacity.ToString(
                CultureInfo.CurrentCulture);
        TopMostCheckBox.IsChecked = currentConfig.TopMost;
        ClickThroughCheckBox.IsChecked = currentConfig.ClickThrough;
        HighlightNewChatRowsCheckBox.IsChecked =
            currentConfig.HighlightNewChatRows;
        EnableChatTextShadowCheckBox.IsChecked =
            currentConfig.EnableChatTextShadow;
        EnableBoldMessageTextCheckBox.IsChecked =
            currentConfig.EnableBoldMessageText;
        ShowChatToggleButtonsCheckBox.IsChecked =
            currentConfig.ShowChatToggleButtons;
        ShowChatFilterToggleCheckBox.IsChecked =
            currentConfig.ShowChatFilterToggle;
        ShowMentionHighlightToggleCheckBox.IsChecked =
            currentConfig.ShowMentionHighlightToggle;
        ShowFieldBossAlarmButtonCheckBox.IsChecked =
            currentConfig.ShowFieldBossAlarmButton;
        ShowCollapseButtonCheckBox.IsChecked =
            currentConfig.ShowCollapseButton;
        ShowChatSeparatorsCheckBox.IsChecked =
            currentConfig.ShowChatSeparators;
        ShowChatZebraStripesCheckBox.IsChecked =
            currentConfig.ShowChatZebraStripes;
        ShowChatColorBandCheckBox.IsChecked =
            currentConfig.ShowChatColorBand;
        ChatColorBandPositionComboBox.SelectedIndex =
            AppConfig.NormalizeChatColorBandPosition(
                currentConfig.ChatColorBandPosition) ==
            AppConfig.ChatColorBandPositionRight
                ? 1
                : 0;
        CollapseSideComboBox.SelectedIndex =
            AppConfig.NormalizeCollapseSide(currentConfig.CollapseSide) switch
            {
                AppConfig.CollapseSideLeft => 0,
                AppConfig.CollapseSideTop => 2,
                AppConfig.CollapseSideBottom => 3,
                _ => 1
            };
        EdgeHandleThicknessSlider.Value =
            currentConfig.EdgeHandleThickness;
        EdgeHandleOpacitySlider.Value =
            currentConfig.EdgeHandleOpacity;
        ShowWorldChatCheckBox.IsChecked = currentConfig.ShowWorldChat;
        ShowChannelChatCheckBox.IsChecked = currentConfig.ShowChannelChat;
        ShowPartyChatCheckBox.IsChecked = currentConfig.ShowPartyChat;
        ShowGuildChatCheckBox.IsChecked = currentConfig.ShowGuildChat;
        ShowNewbieChatCheckBox.IsChecked = currentConfig.ShowNewbieChat;
        ShowTalkChatCheckBox.IsChecked = currentConfig.ShowTalkChat;
        EnableChatFilterCheckBox.IsChecked =
            currentConfig.EnableChatFilter;
        ChatFilterKeywordsTextBox.Text = currentConfig.ChatFilterKeywords;
        HiddenChatKeywordsTextBox.Text =
            currentConfig.HiddenChatKeywords ?? string.Empty;
        IncludeSenderNameInHiddenChatKeywordsCheckBox.IsChecked =
            currentConfig.IncludeSenderNameInHiddenChatKeywords;
        EnableMentionNotificationCheckBox.IsChecked =
            currentConfig.EnableMentionNotification;
        EnableMentionSoundCheckBox.IsChecked =
            currentConfig.EnableMentionSound;
        MentionKeywordsTextBox.Text =
            currentConfig.MentionKeywords ?? string.Empty;
        MentionSoundFilePathTextBox.Text =
            currentConfig.MentionSoundFilePath ?? string.Empty;
        EnableTalkHighlightCheckBox.IsChecked =
            currentConfig.EnableTalkHighlight;
        EnableTalkSoundCheckBox.IsChecked =
            currentConfig.EnableTalkSound;
        TalkSoundFilePathTextBox.Text =
            currentConfig.TalkSoundFilePath ?? string.Empty;
        EnableFieldBossAlarmSoundCheckBox.IsChecked =
            currentConfig.EnableFieldBossAlarmSound;
        FieldBossAlarmSoundFilePathTextBox.Text =
            currentConfig.FieldBossAlarmSoundFilePath ?? string.Empty;
        FieldBossAlarmAdvanceComboBox.SelectedIndex =
            currentConfig.FieldBossAlarmAdvanceMinutes switch
            {
                10 => 0,
                3 => 2,
                0 => 3,
                _ => 1
            };
        ShowDebugPanelCheckBox.IsChecked =
            currentConfig.ShowDebugPanel;
        InitializeBuildStatusSettings(currentConfig);
        InitializeStatusMonitorSettings(currentConfig.StatusMonitor);
        UpdateColorPreviews();
        CategoryListBox.SelectedIndex = 0;
    }

    private void CategoryListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        string? navigationKey =
            (CategoryListBox.SelectedItem as ListBoxItem)?.Tag as string;
        if (string.IsNullOrWhiteSpace(navigationKey))
        {
            return;
        }

        _settingsNavigation.Navigate(navigationKey);
    }

    private void CategoryListBox_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        var item = ItemsControl.ContainerFromElement(
            CategoryListBox,
            e.OriginalSource as DependencyObject) as ListBoxItem;
        if (item?.IsSelected != true ||
            item.Tag is not string navigationKey)
        {
            return;
        }

        _settingsNavigation.Navigate(navigationKey);
    }

    private SettingsNavigationController CreateSettingsNavigation()
    {
        FrameworkElement[] allContainers =
        [
            DisplaySettingsPanel,
            AppearanceActionsPanel,
            ColorSettingsPanel,
            ChatSettingsPanel,
            ChatNotificationSettingsPanel,
            TalkSettingsPanel,
            BuildStatusSettingsPanel,
            StatusMonitorSettingsPanel,
            NetworkSettingsPanel,
            AdvancedSettingsPanel,
            AboutSettingsPanel
        ];

        var pages = new Dictionary<string, SettingsPageDefinition>
        {
            ["Appearance"] = new(
                "外観",
                [
                    DisplaySettingsPanel,
                    AppearanceActionsPanel,
                    ColorSettingsPanel
                ],
                new Dictionary<string, FrameworkElement>
                {
                    ["Font"] = AppearanceFontSection,
                    ["Layout"] = AppearanceLayoutSection,
                    ["MenuBar"] = AppearanceMenuBarSection,
                    ["Collapse"] = AppearanceCollapseSection,
                    ["Color"] = AppearanceColorSection
                }),
            ["ChatDisplay"] = new(
                "チャット表示",
                [ChatSettingsPanel, AdvancedSettingsPanel, TalkSettingsPanel],
                new Dictionary<string, FrameworkElement>
                {
                    ["Channels"] = ChatChannelsSection,
                    ["Filter"] = ChatFilterSection,
                    ["Highlight"] = ChatHighlightSection,
                    ["Talk"] = ChatTalkSection
                }),
            ["ChatNotification"] = new(
                "チャット通知",
                [ChatNotificationSettingsPanel],
                new Dictionary<string, FrameworkElement>
                {
                    ["Alarm"] = FieldBossAlarmSection
                }),
            ["System"] = new(
                "システム",
                [NetworkSettingsPanel],
                new Dictionary<string, FrameworkElement>
                {
                    ["Network"] = SystemNetworkSection,
                    ["Startup"] = SystemStartupSection,
                    ["Hotkeys"] = SystemHotkeysSection,
                    ["Debug"] = SystemDebugSection
                }),
            ["BuildStatus"] = new(
                "クラス・心相晶表示",
                [BuildStatusSettingsPanel],
                new Dictionary<string, FrameworkElement>
                {
                    ["Display"] = BuildStatusDisplaySection,
                    ["Registration"] = BuildStatusRegistrationSection
                }),
            ["StatusMonitor"] = new(
                "ステータスモニター",
                [StatusMonitorSettingsPanel],
                new Dictionary<string, FrameworkElement>
                {
                    ["Display"] = StatusMonitorDisplaySection,
                    ["Layout"] = StatusMonitorLayoutSection,
                    ["Appearance"] = StatusMonitorAppearanceSection
                }),
            ["About"] = new(
                "About",
                [AboutSettingsPanel],
                new Dictionary<string, FrameworkElement>())
        };

        return new SettingsNavigationController(
            SettingsPageScrollViewer,
            SettingsPageTitleTextBlock,
            allContainers,
            pages);
    }

    private void SettingsTitleBar_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left ||
            IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // マウスボタンが解放済みの場合は移動を開始しません。
        }
    }

    private void OpenHotkeySettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        NavigateToHotkeySettings();
    }

    private void NavigateToHotkeySettings()
    {
        if (SystemHotkeysNavigationItem.IsSelected)
        {
            _settingsNavigation.Navigate("System:Hotkeys");
            return;
        }

        CategoryListBox.SelectedItem = SystemHotkeysNavigationItem;
    }

    private void InitializeHotkeyControls(HotkeySettings? settings)
    {
        HotkeySettings effectiveSettings = settings ?? new HotkeySettings();
        _clickThroughHotkey =
            effectiveSettings.ClickThroughToggle?.Clone() ??
            HotkeyGestureConfig.CreateDefaultClickThrough();
        _collapseHotkey =
            effectiveSettings.CollapseToggle?.Clone() ??
            HotkeyGestureConfig.CreateDefaultCollapse();
        _fieldBossAlarmHotkey =
            effectiveSettings.FieldBossAlarmToggle?.Clone() ??
            HotkeyGestureConfig.CreateUnset();

        _updatingHotkeyControls = true;
        try
        {
            ClickThroughHotkeyControlCheckBox.IsChecked =
                _clickThroughHotkey.Control;
            ClickThroughHotkeyShiftCheckBox.IsChecked =
                _clickThroughHotkey.Shift;
            ClickThroughHotkeyAltCheckBox.IsChecked =
                _clickThroughHotkey.Alt;
            CollapseHotkeyControlCheckBox.IsChecked =
                _collapseHotkey.Control;
            CollapseHotkeyShiftCheckBox.IsChecked =
                _collapseHotkey.Shift;
            CollapseHotkeyAltCheckBox.IsChecked =
                _collapseHotkey.Alt;
            FieldBossAlarmHotkeyControlCheckBox.IsChecked =
                _fieldBossAlarmHotkey.Control;
            FieldBossAlarmHotkeyShiftCheckBox.IsChecked =
                _fieldBossAlarmHotkey.Shift;
            FieldBossAlarmHotkeyAltCheckBox.IsChecked =
                _fieldBossAlarmHotkey.Alt;
        }
        finally
        {
            _updatingHotkeyControls = false;
        }

        UpdateHotkeyKeyDisplays();
    }

    private void HotkeyKeyTextBox_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not TextBox textBox ||
            !TryGetHotkeyAction(textBox, out HotkeyAction action))
        {
            return;
        }

        e.Handled = true;
        BeginHotkeyCapture(action, textBox);
    }

    private void HotkeyKeyTextBox_PreviewMouseRightButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (sender is not TextBox textBox ||
            !TryGetHotkeyAction(textBox, out HotkeyAction action))
        {
            return;
        }

        e.Handled = true;
        ClearHotkey(action);
    }

    private void HotkeyKeyTextBox_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (sender is not TextBox textBox ||
            !TryGetHotkeyAction(textBox, out HotkeyAction action) ||
            _capturingHotkeyAction != action)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            SetHotkeyStatus(action, string.Empty);
            EndHotkeyCapture();
            return;
        }

        Key key = ResolveInputKey(e);
        int virtualKey = KeyInterop.VirtualKeyFromKey(key);
        HotkeyGestureConfig candidate = GetHotkey(action).Clone();
        candidate.VirtualKey = virtualKey;

        HotkeyValidationError validationError = HotkeyUtilities.Validate(
            candidate,
            required: action == HotkeyAction.ClickThroughToggle);
        if (validationError != HotkeyValidationError.None)
        {
            SetHotkeyStatus(
                action,
                validationError == HotkeyValidationError.ProhibitedCombination
                    ? "このキーの組み合わせは登録できません。"
                    : "このキーは登録できません。");
            return;
        }

        HotkeyAction? otherAction = Enum.GetValues<HotkeyAction>()
            .Where(other =>
                other != action &&
                HotkeyUtilities.AreEqual(candidate, GetHotkey(other)))
            .Cast<HotkeyAction?>()
            .FirstOrDefault();
        if (otherAction is { } duplicateAction)
        {
            SetHotkeyStatus(
                action,
                $"{HotkeyUtilities.GetActionDisplayName(duplicateAction)}で使用されています。");
            return;
        }

        SetHotkey(action, candidate);
        EndHotkeyCapture();
        ValidateHotkeyCandidates(showMessages: true);
    }

    private void HotkeyKeyTextBox_LostKeyboardFocus(
        object sender,
        KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            TryGetHotkeyAction(element, out HotkeyAction action) &&
            _capturingHotkeyAction == action)
        {
            EndHotkeyCapture();
        }
    }

    private static Key ResolveInputKey(KeyEventArgs e)
    {
        return e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key
        };
    }

    private void HotkeyModifierCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (_updatingHotkeyControls ||
            sender is not CheckBox checkBox ||
            !TryGetHotkeyAction(checkBox, out HotkeyAction action))
        {
            return;
        }

        HotkeyGestureConfig hotkey = GetHotkey(action);
        if (action == HotkeyAction.ClickThroughToggle)
        {
            hotkey.Control =
                ClickThroughHotkeyControlCheckBox.IsChecked == true;
            hotkey.Shift =
                ClickThroughHotkeyShiftCheckBox.IsChecked == true;
            hotkey.Alt = ClickThroughHotkeyAltCheckBox.IsChecked == true;
        }
        else if (action == HotkeyAction.CollapseToggle)
        {
            hotkey.Control = CollapseHotkeyControlCheckBox.IsChecked == true;
            hotkey.Shift = CollapseHotkeyShiftCheckBox.IsChecked == true;
            hotkey.Alt = CollapseHotkeyAltCheckBox.IsChecked == true;
        }
        else
        {
            hotkey.Control =
                FieldBossAlarmHotkeyControlCheckBox.IsChecked == true;
            hotkey.Shift =
                FieldBossAlarmHotkeyShiftCheckBox.IsChecked == true;
            hotkey.Alt =
                FieldBossAlarmHotkeyAltCheckBox.IsChecked == true;
        }

        ValidateHotkeyCandidates(showMessages: true);
        UpdateHotkeyKeyDisplays();
    }

    private void ClearHotkeyButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            TryGetHotkeyAction(element, out HotkeyAction action))
        {
            ClearHotkey(action);
        }
    }

    private void ClearHotkey(HotkeyAction action)
    {
        _capturingHotkeyAction = null;
        UpdateHotkeyKeyDisplays();

        if (action == HotkeyAction.ClickThroughToggle)
        {
            SetHotkeyStatus(
                action,
                "クリック透過切替のホットキーは必須です。");
            return;
        }

        GetHotkey(action).VirtualKey = null;
        EndHotkeyCapture();
        ValidateHotkeyCandidates(showMessages: true);
    }

    private void BeginHotkeyCapture(
        HotkeyAction action,
        TextBox textBox)
    {
        _capturingHotkeyAction = action;
        SetHotkeyStatus(action, string.Empty);
        UpdateHotkeyKeyDisplays();
        textBox.Focus();
        Keyboard.Focus(textBox);
    }

    private void EndHotkeyCapture()
    {
        _capturingHotkeyAction = null;
        UpdateHotkeyKeyDisplays();
    }

    private void UpdateHotkeyKeyDisplays()
    {
        ClickThroughHotkeyKeyTextBox.Text =
            _capturingHotkeyAction == HotkeyAction.ClickThroughToggle
                ? "キーを押してください"
                : _clickThroughHotkey.VirtualKey is { } clickVirtualKey
                    ? HotkeyUtilities.FormatKey(clickVirtualKey)
                    : "未設定";
        CollapseHotkeyKeyTextBox.Text =
            _capturingHotkeyAction == HotkeyAction.CollapseToggle
                ? "キーを押してください"
                : _collapseHotkey.VirtualKey is { } collapseVirtualKey
                    ? HotkeyUtilities.FormatKey(collapseVirtualKey)
                    : "未設定";
        FieldBossAlarmHotkeyKeyTextBox.Text =
            _capturingHotkeyAction == HotkeyAction.FieldBossAlarmToggle
                ? "キーを押してください"
                : _fieldBossAlarmHotkey.VirtualKey is { } alarmVirtualKey
                    ? HotkeyUtilities.FormatKey(alarmVirtualKey)
                    : "未設定";
    }

    private bool ValidateHotkeyCandidates(bool showMessages)
    {
        string clickThroughError = CreateValidationMessage(
            HotkeyUtilities.Validate(
                _clickThroughHotkey,
                required: true),
            requiredMessage: "クリック透過切替のホットキーは必須です。");
        string collapseError = CreateValidationMessage(
            HotkeyUtilities.Validate(
                _collapseHotkey,
                required: false),
            requiredMessage: string.Empty);
        string alarmError = CreateValidationMessage(
            HotkeyUtilities.Validate(
                _fieldBossAlarmHotkey,
                required: false),
            requiredMessage: string.Empty);

        if (string.IsNullOrEmpty(clickThroughError) &&
            string.IsNullOrEmpty(collapseError) &&
            string.IsNullOrEmpty(alarmError))
        {
            MarkDuplicateHotkeys(
                ref clickThroughError,
                ref collapseError,
                ref alarmError);
        }

        if (showMessages)
        {
            SetHotkeyStatus(
                HotkeyAction.ClickThroughToggle,
                clickThroughError);
            SetHotkeyStatus(
                HotkeyAction.CollapseToggle,
                collapseError);
            SetHotkeyStatus(
                HotkeyAction.FieldBossAlarmToggle,
                alarmError);
        }

        return string.IsNullOrEmpty(clickThroughError) &&
               string.IsNullOrEmpty(collapseError) &&
               string.IsNullOrEmpty(alarmError);
    }

    private static string CreateValidationMessage(
        HotkeyValidationError error,
        string requiredMessage)
    {
        return error switch
        {
            HotkeyValidationError.None => string.Empty,
            HotkeyValidationError.Required => requiredMessage,
            HotkeyValidationError.ProhibitedCombination =>
                "このキーの組み合わせは登録できません。",
            _ => "このキーは登録できません。"
        };
    }

    private void MarkDuplicateHotkeys(
        ref string clickThroughError,
        ref string collapseError,
        ref string alarmError)
    {
        var errors = new Dictionary<HotkeyAction, string>
        {
            [HotkeyAction.ClickThroughToggle] = clickThroughError,
            [HotkeyAction.CollapseToggle] = collapseError,
            [HotkeyAction.FieldBossAlarmToggle] = alarmError
        };
        HotkeyAction[] actions = Enum.GetValues<HotkeyAction>();

        for (int firstIndex = 0; firstIndex < actions.Length; firstIndex++)
        {
            for (int secondIndex = firstIndex + 1;
                 secondIndex < actions.Length;
                 secondIndex++)
            {
                HotkeyAction first = actions[firstIndex];
                HotkeyAction second = actions[secondIndex];
                if (!HotkeyUtilities.AreEqual(
                        GetHotkey(first),
                        GetHotkey(second)))
                {
                    continue;
                }

                errors[first] =
                    $"{HotkeyUtilities.GetActionDisplayName(second)}で使用されています。";
                errors[second] =
                    $"{HotkeyUtilities.GetActionDisplayName(first)}で使用されています。";
            }
        }

        clickThroughError = errors[HotkeyAction.ClickThroughToggle];
        collapseError = errors[HotkeyAction.CollapseToggle];
        alarmError = errors[HotkeyAction.FieldBossAlarmToggle];
    }

    private void SetHotkeyStatus(HotkeyAction action, string message)
    {
        TextBlock statusText = action switch
        {
            HotkeyAction.ClickThroughToggle => ClickThroughHotkeyStatusText,
            HotkeyAction.CollapseToggle => CollapseHotkeyStatusText,
            _ => FieldBossAlarmHotkeyStatusText
        };
        statusText.Text = message;
        statusText.Visibility = string.IsNullOrEmpty(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private HotkeyGestureConfig GetHotkey(HotkeyAction action)
    {
        return action switch
        {
            HotkeyAction.ClickThroughToggle => _clickThroughHotkey,
            HotkeyAction.CollapseToggle => _collapseHotkey,
            _ => _fieldBossAlarmHotkey
        };
    }

    private void SetHotkey(
        HotkeyAction action,
        HotkeyGestureConfig hotkey)
    {
        if (action == HotkeyAction.ClickThroughToggle)
        {
            _clickThroughHotkey = hotkey;
        }
        else if (action == HotkeyAction.CollapseToggle)
        {
            _collapseHotkey = hotkey;
        }
        else
        {
            _fieldBossAlarmHotkey = hotkey;
        }
    }

    private static bool TryGetHotkeyAction(
        FrameworkElement element,
        out HotkeyAction action)
    {
        string? actionName = element.Tag as string;
        action = actionName switch
        {
            "ClickThroughToggle" => HotkeyAction.ClickThroughToggle,
            "CollapseToggle" => HotkeyAction.CollapseToggle,
            "FieldBossAlarmToggle" => HotkeyAction.FieldBossAlarmToggle,
            _ => default
        };
        return actionName is "ClickThroughToggle" or
            "CollapseToggle" or
            "FieldBossAlarmToggle";
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        DependencyObject? current = source;

        while (current is not null)
        {
            if (current is Button)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void InitializeBuildStatusSettings(AppConfig config)
    {
        ShowBuildStatusWindowCheckBox.IsChecked =
            config.ShowBuildStatusWindow;
        EnableBuildStatusWarningsCheckBox.IsChecked =
            config.EnableBuildStatusWarnings;
        BuildStatusScaleSlider.Value = config.BuildStatusWindowScale;
        BuildStatusWidthSlider.Value = config.BuildStatusWindowWidth;
        BuildStatusBackgroundOpacitySlider.Value =
            config.BuildStatusBackgroundOpacity;

        _buildStatusRegistrations.AddRange(
            config.BuildStatusRegistrations.Select(
                registration => registration.Clone()));

        IReadOnlyList<BuildStatusClassOption> classOptions =
            CreateBuildStatusClassOptions();
        BuildStatusClassComboBox.ItemsSource = classOptions;
        BuildStatusCultivateComboBox.ItemsSource =
            BuildStatusCaptureManager.KnownCultivateNames
                .OrderBy(pair => pair.Key)
                .Select(pair => new BuildStatusOption(pair.Key, pair.Value))
                .ToList();
        BuildStatusClassOption selectedClass =
            classOptions.FirstOrDefault(option =>
                _currentBuildStatus.TalentId is { } talentId &&
                option.TalentIds.Contains(talentId))
            ?? classOptions[0];
        BuildStatusClassComboBox.SelectedItem = selectedClass;
        if (_currentBuildStatus.TalentId is { } currentTalentId)
        {
            BuildStatusTypeComboBox.SelectedItem =
                ((IEnumerable<BuildStatusOption>)
                    BuildStatusTypeComboBox.ItemsSource)
                .FirstOrDefault(option => option.Id == currentTalentId);
        }

        if (BuildStatusTypeComboBox.SelectedIndex < 0)
        {
            BuildStatusTypeComboBox.SelectedIndex = 0;
        }

        BuildStatusCultivateComboBox.SelectedIndex = 0;

        string typeText = _currentBuildStatus.IsTypeUnselected
            ? "型未選択"
            : _currentBuildStatus.TypeName ?? "読取中";
        string cultivateText = _currentBuildStatus.IsCultivateDisabled
            ? "無効"
            : _currentBuildStatus.CultivateName ?? "読取中";
        CurrentBuildStatusTextBlock.Text =
            $"{typeText} ｜ {cultivateText}";
        RegisterCurrentBuildStatusButton.IsEnabled =
            _currentBuildStatus.TalentId.HasValue &&
            _currentBuildStatus.CultivateAreaId.HasValue;

        BuildStatusRegistrationsItemsControl.ItemsSource =
            _buildStatusRegistrationRows;
        RefreshBuildStatusRegistrationRows();
    }

    private void BuildStatusClassComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (BuildStatusClassComboBox.SelectedItem is not
                BuildStatusClassOption selectedClass)
        {
            BuildStatusTypeComboBox.ItemsSource = null;
            return;
        }

        BuildStatusTypeComboBox.ItemsSource = selectedClass.TalentIds
            .Where(BuildStatusCaptureManager.KnownTypeNames.ContainsKey)
            .Select(talentId => new BuildStatusOption(
                talentId,
                BuildStatusCaptureManager.KnownTypeNames[talentId]))
            .ToList();
        BuildStatusTypeComboBox.SelectedIndex = 0;
    }

    private static IReadOnlyList<BuildStatusClassOption>
        CreateBuildStatusClassOptions()
    {
        return
        [
            new("ストームブレイド", [101, 102]),
            new("フロストメイジ", [104, 105]),
            new("ディバインアーチャー", [116, 117]),
            new("ヴァーダントオラクル", [110, 111]),
            new("ヘヴィガーディアン", [113, 114]),
            new("ビートパフォーマー", [119, 120]),
            new("ゲイルランサー", [107, 108]),
            new("ツインストライカー", [124, 125]),
            new("シールドナイト", [122, 123])
        ];
    }

    private void RegisterCurrentBuildStatusButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_currentBuildStatus.TalentId is not { } talentId ||
            _currentBuildStatus.CultivateAreaId is not { } cultivateAreaId)
        {
            return;
        }

        AddBuildStatusRegistration(talentId, cultivateAreaId);
    }

    private void AddBuildStatusRegistrationButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (BuildStatusTypeComboBox.SelectedItem is not
                BuildStatusOption type ||
            BuildStatusCultivateComboBox.SelectedItem is not
                BuildStatusOption cultivate)
        {
            return;
        }

        AddBuildStatusRegistration(type.Id, cultivate.Id);
    }

    private void AddBuildStatusRegistration(
        int talentId,
        int cultivateAreaId)
    {
        if (_buildStatusRegistrations.Any(registration =>
                registration.TalentId == talentId &&
                registration.CultivateAreaId == cultivateAreaId))
        {
            return;
        }

        _buildStatusRegistrations.Add(new BuildStatusRegistration
        {
            TalentId = talentId,
            CultivateAreaId = cultivateAreaId
        });
        RefreshBuildStatusRegistrationRows();
    }

    private void DeleteBuildStatusRegistrationButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button
            {
                Tag: BuildStatusRegistrationRow row
            })
        {
            return;
        }

        _buildStatusRegistrations.RemoveAll(registration =>
            registration.TalentId == row.TalentId &&
            registration.CultivateAreaId == row.CultivateAreaId);
        RefreshBuildStatusRegistrationRows();
    }

    private void RefreshBuildStatusRegistrationRows()
    {
        _buildStatusRegistrationRows.Clear();

        foreach (BuildStatusRegistration registration in
                 _buildStatusRegistrations
                     .OrderBy(registration =>
                         BuildStatusCaptureManager.KnownTypeNames.TryGetValue(
                             registration.TalentId,
                             out string? typeName)
                             ? typeName
                             : string.Empty,
                         StringComparer.CurrentCulture)
                     .ThenBy(registration => registration.CultivateAreaId))
        {
            string typeName =
                BuildStatusCaptureManager.KnownTypeNames.TryGetValue(
                    registration.TalentId,
                    out string? knownTypeName)
                    ? knownTypeName
                    : $"型{registration.TalentId}";
            string cultivateName =
                BuildStatusCaptureManager.KnownCultivateNames.TryGetValue(
                    registration.CultivateAreaId,
                    out string? knownCultivateName)
                    ? knownCultivateName
                    : $"心相晶{registration.CultivateAreaId}";

            _buildStatusRegistrationRows.Add(
                new BuildStatusRegistrationRow(
                    registration.TalentId,
                    registration.CultivateAreaId,
                    $"{typeName} ｜ {cultivateName}"));
        }

        NoBuildStatusRegistrationsTextBlock.Visibility =
            _buildStatusRegistrationRows.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateHotkeyCandidates(showMessages: true))
        {
            NavigateToHotkeySettings();
            return;
        }

        if (!int.TryParse(
                FontSizeTextBox.Text,
                NumberStyles.Integer,
                CultureInfo.CurrentCulture,
                out int fontSize))
        {
            MessageBox.Show(
                this,
                "フォントサイズには整数を入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (fontSize < 8 || fontSize > 48)
        {
            MessageBox.Show(
                this,
                "フォントサイズは8～48の範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(
                TimeColumnWidthTextBox.Text,
                NumberStyles.Integer,
                CultureInfo.CurrentCulture,
                out int timeColumnWidth) ||
            timeColumnWidth < AppConfig.MinTimeColumnWidth ||
            timeColumnWidth > AppConfig.MaxTimeColumnWidth)
        {
            MessageBox.Show(
                this,
                $"時刻列の幅は{AppConfig.MinTimeColumnWidth}～{AppConfig.MaxTimeColumnWidth}pxの範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(
                SenderNameColumnWidthTextBox.Text,
                NumberStyles.Integer,
                CultureInfo.CurrentCulture,
                out int senderNameColumnWidth) ||
            senderNameColumnWidth < AppConfig.MinSenderNameColumnWidth ||
            senderNameColumnWidth > AppConfig.MaxSenderNameColumnWidth)
        {
            MessageBox.Show(
                this,
                $"名前列の幅は{AppConfig.MinSenderNameColumnWidth}～{AppConfig.MaxSenderNameColumnWidth}pxの範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.TryParse(
                BackgroundOpacityTextBox.Text,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out double backgroundOpacity))
        {
            MessageBox.Show(
                this,
                "背景不透明度には小数を入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.IsFinite(backgroundOpacity) ||
            backgroundOpacity < 0.0 ||
            backgroundOpacity > 1.0)
        {
            MessageBox.Show(
                this,
                "背景不透明度は0.0～1.0の範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.TryParse(
                TextOpacityTextBox.Text,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out double textOpacity))
        {
            MessageBox.Show(
                this,
                "文字不透明度には小数を入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.IsFinite(textOpacity) ||
            textOpacity < 0.0 ||
            textOpacity > 1.0)
        {
            MessageBox.Show(
                this,
                "文字不透明度は0.0～1.0の範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.TryParse(
                MenuBackgroundOpacityTextBox.Text,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out double menuBackgroundOpacity))
        {
            MessageBox.Show(
                this,
                "メニューバー背景不透明度には小数を入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!double.IsFinite(menuBackgroundOpacity) ||
            menuBackgroundOpacity < 0.0 ||
            menuBackgroundOpacity > 1.0)
        {
            MessageBox.Show(
                this,
                "メニューバー背景不透明度は0.0～1.0の範囲で入力してください。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        SavedConfig = new AppConfig
        {
            CaptureDeviceName =
                (CaptureDeviceComboBox.SelectedItem as CaptureDeviceOption)?.Name
                ?? _currentConfig.CaptureDeviceName,
            ExeNames = [.. _currentConfig.ExeNames],
            FontSize = fontSize,
            ChatFontFamily =
                ChatFontFamilyComboBox.SelectedItem as string
                ?? ChatFontCatalog.DefaultFontFamilyName,
            EnableBoldMessageText =
                EnableBoldMessageTextCheckBox.IsChecked == true,
            TimeColumnWidth = timeColumnWidth,
            SenderNameColumnWidth = senderNameColumnWidth,
            BackgroundOpacity = backgroundOpacity,
            TextOpacity = textOpacity,
            MenuBackgroundOpacity = menuBackgroundOpacity,
            ClickThrough = ClickThroughCheckBox.IsChecked == true,
            HighlightNewChatRows =
                HighlightNewChatRowsCheckBox.IsChecked == true,
            EnableChatTextShadow =
                EnableChatTextShadowCheckBox.IsChecked == true,
            ChatTextShadowColor = _chatTextShadowColor,
            ShowChatToggleButtons =
                ShowChatToggleButtonsCheckBox.IsChecked == true,
            ShowChatFilterToggle =
                ShowChatFilterToggleCheckBox.IsChecked == true,
            ShowMentionHighlightToggle =
                ShowMentionHighlightToggleCheckBox.IsChecked == true,
            ShowFieldBossAlarmButton =
                ShowFieldBossAlarmButtonCheckBox.IsChecked == true,
            ShowCollapseButton =
                ShowCollapseButtonCheckBox.IsChecked == true,
            ShowChatSeparators =
                ShowChatSeparatorsCheckBox.IsChecked == true,
            ShowChatZebraStripes =
                ShowChatZebraStripesCheckBox.IsChecked == true,
            ShowChatColorBand =
                ShowChatColorBandCheckBox.IsChecked == true,
            ChatColorBandPosition =
                (ChatColorBandPositionComboBox.SelectedItem as ComboBoxItem)
                    ?.Tag as string
                ?? AppConfig.ChatColorBandPositionLeft,
            WindowLeft = _currentConfig.WindowLeft,
            WindowTop = _currentConfig.WindowTop,
            WindowWidth = _currentConfig.WindowWidth,
            WindowHeight = _currentConfig.WindowHeight,
            StatusMonitor = ReadStatusMonitorSettings(),
            BuildStatusWindowLeft = _currentConfig.BuildStatusWindowLeft,
            BuildStatusWindowTop = _currentConfig.BuildStatusWindowTop,
            ShowBuildStatusWindow =
                ShowBuildStatusWindowCheckBox.IsChecked == true,
            EnableBuildStatusWarnings =
                EnableBuildStatusWarningsCheckBox.IsChecked == true,
            BuildStatusWindowScale = BuildStatusScaleSlider.Value,
            BuildStatusWindowWidth = BuildStatusWidthSlider.Value,
            BuildStatusBackgroundOpacity =
                BuildStatusBackgroundOpacitySlider.Value,
            BuildStatusRegistrations = _buildStatusRegistrations
                .Select(registration => registration.Clone())
                .ToList(),
            ShowWorldChat = ShowWorldChatCheckBox.IsChecked == true,
            ShowChannelChat = ShowChannelChatCheckBox.IsChecked == true,
            ShowPartyChat = ShowPartyChatCheckBox.IsChecked == true,
            ShowGuildChat = ShowGuildChatCheckBox.IsChecked == true,
            ShowNewbieChat = ShowNewbieChatCheckBox.IsChecked == true,
            ShowTalkChat = ShowTalkChatCheckBox.IsChecked == true,
            EnableChatFilter =
                EnableChatFilterCheckBox.IsChecked == true,
            ChatFilterKeywords = ChatFilterKeywordsTextBox.Text.Trim(),
            HiddenChatKeywords = HiddenChatKeywordsTextBox.Text.Trim(),
            IncludeSenderNameInHiddenChatKeywords =
                IncludeSenderNameInHiddenChatKeywordsCheckBox.IsChecked ==
                true,
            WorldChatTextColor = _worldChatTextColor,
            ChannelChatTextColor = _channelChatTextColor,
            PartyChatTextColor = _partyChatTextColor,
            GuildChatTextColor = _guildChatTextColor,
            NewbieChatTextColor = _newbieChatTextColor,
            TalkChatTextColor = _talkChatTextColor,
            ChatBackgroundColor = _chatBackgroundColor,
            MenuBackgroundColor = _menuBackgroundColor,
            EnableMentionNotification =
                EnableMentionNotificationCheckBox.IsChecked == true,
            EnableMentionSound =
                EnableMentionSoundCheckBox.IsChecked == true,
            MentionKeywords = MentionKeywordsTextBox.Text.Trim(),
            MentionHighlightColor = _mentionHighlightColor,
            MentionSoundFilePath =
                MentionSoundFilePathTextBox.Text.Trim(),
            EnableTalkHighlight =
                EnableTalkHighlightCheckBox.IsChecked == true,
            TalkHighlightBackgroundColor =
                _talkHighlightBackgroundColor,
            EnableTalkSound =
                EnableTalkSoundCheckBox.IsChecked == true,
            TalkSoundFilePath =
                TalkSoundFilePathTextBox.Text.Trim(),
            FieldBossAlarmTextColor = _fieldBossAlarmTextColor,
            FieldBossAlarmHighlightColor = _fieldBossAlarmHighlightColor,
            EnableFieldBossAlarmSound =
                EnableFieldBossAlarmSoundCheckBox.IsChecked == true,
            FieldBossAlarmSoundFilePath =
                FieldBossAlarmSoundFilePathTextBox.Text.Trim(),
            FieldBossAlarmAdvanceMinutes =
                int.TryParse(
                    (FieldBossAlarmAdvanceComboBox.SelectedItem as ComboBoxItem)
                        ?.Tag as string,
                    out int alarmAdvanceMinutes)
                    ? alarmAdvanceMinutes
                    : 5,
            ShowDebugPanel = ShowDebugPanelCheckBox.IsChecked == true,
            TopMost = TopMostCheckBox.IsChecked == true,
            CollapseSide =
                (CollapseSideComboBox.SelectedItem as ComboBoxItem)
                    ?.Tag as string
                ?? AppConfig.CollapseSideRight,
            EdgeHandleThickness = EdgeHandleThicknessSlider.Value,
            EdgeHandleOpacity = EdgeHandleOpacitySlider.Value,
            CheckForUpdatesOnStartup =
                CheckForUpdatesOnStartupCheckBox.IsChecked == true,
            Hotkeys = new HotkeySettings
            {
                ClickThroughToggle = _clickThroughHotkey.Clone(),
                CollapseToggle = _collapseHotkey.Clone(),
                FieldBossAlarmToggle = _fieldBossAlarmHotkey.Clone()
            },
            LastSuccessfulUpdateCheckUtc =
                _currentConfig.LastSuccessfulUpdateCheckUtc,
            LastNotifiedVersion =
                _currentConfig.LastNotifiedVersion
        };

        DialogResult = true;
    }

    private void InitializeChatFontChoices(string? configuredFontFamilyName)
    {
        IReadOnlyList<string> availableNames =
            ChatFontCatalog.GetAvailableFontFamilyNames(
                configuredFontFamilyName);
        ChatFontFamilyComboBox.ItemsSource = availableNames;

        string resolvedName =
            ChatFontCatalog.Resolve(configuredFontFamilyName).Source;
        ChatFontFamilyComboBox.SelectedItem = availableNames.FirstOrDefault(
            name => string.Equals(
                name,
                configuredFontFamilyName?.Trim(),
                StringComparison.OrdinalIgnoreCase))
            ?? availableNames.FirstOrDefault(name => string.Equals(
                name,
                resolvedName,
                StringComparison.OrdinalIgnoreCase))
            ?? availableNames[0];
    }

    private void ReloadCaptureDevicesButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        string? selectedName =
            (CaptureDeviceComboBox.SelectedItem as CaptureDeviceOption)?.Name;

        LoadCaptureDevices(
            selectedName ?? _currentConfig.CaptureDeviceName,
            false);
    }

    private void LoadCaptureDevices(
        string? preferredDeviceName,
        bool isInitialLoad)
    {
        try
        {
            List<ICaptureDevice> devices = CaptureDeviceList.Instance
                .Cast<ICaptureDevice>()
                .Where(device =>
                    !string.IsNullOrWhiteSpace(device.Name))
                .ToList();
            List<CaptureDeviceOption> loadedOptions = devices
                .Select(CreateCaptureDeviceOption)
                .ToList();

            EnsureUniqueDisplayNames(loadedOptions);

            _captureDeviceOptions.Clear();
            _captureDeviceOptions.AddRange(loadedOptions);
            CaptureDeviceComboBox.Items.Refresh();

            if (_captureDeviceOptions.Count == 0)
            {
                CaptureDeviceComboBox.SelectedItem = null;
                ShowCaptureDeviceStatus(
                    "利用可能なネットワークカードが見つかりません。");
                return;
            }

            string? configuredDeviceName =
                ResolveConfiguredDeviceName(
                    devices,
                    preferredDeviceName);
            CaptureDeviceSelectionResult selection =
                CaptureDeviceSelector.Select(
                    devices,
                    configuredDeviceName,
                    _currentConfig.ExeNames);
            CaptureDeviceComboBox.SelectedItem =
                FindCaptureDevice(selection.Device.Name)
                ?? _captureDeviceOptions[0];

            bool savedDeviceMissing =
                !string.IsNullOrWhiteSpace(_currentConfig.CaptureDeviceName) &&
                !CaptureDeviceSelector.HasSavedDevice(
                    devices,
                    _currentConfig.CaptureDeviceName);

            if (savedDeviceMissing)
            {
                ShowCaptureDeviceStatus(
                    "保存されているネットワークカードが見つかりません。別のカードを選択してください。");
            }
            else
            {
                HideCaptureDeviceStatus();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error loading capture devices");

            if (isInitialLoad || _captureDeviceOptions.Count == 0)
            {
                CaptureDeviceComboBox.SelectedItem = null;
            }

            ShowCaptureDeviceStatus(
                "ネットワークカード一覧を取得できませんでした。Npcapが導入されているか確認してください。");
        }
    }

    private string? ResolveConfiguredDeviceName(
        IReadOnlyList<ICaptureDevice> devices,
        string? preferredDeviceName)
    {
        if (CaptureDeviceSelector.HasSavedDevice(
                devices,
                preferredDeviceName) ||
            string.Equals(
                preferredDeviceName,
                _currentConfig.CaptureDeviceName,
                StringComparison.Ordinal))
        {
            return preferredDeviceName;
        }

        return _currentConfig.CaptureDeviceName;
    }

    private static CaptureDeviceOption CreateCaptureDeviceOption(
        ICaptureDevice device)
    {
        string name = device.Name ?? string.Empty;
        string? description = NormalizeDeviceText(device.Description);
        string? friendlyName = device is LibPcapLiveDevice liveDevice
            ? NormalizeDeviceText(liveDevice.Interface?.FriendlyName)
            : null;
        string displayName = CreateDisplayName(
            name,
            friendlyName,
            description);

        return new CaptureDeviceOption(
            name,
            friendlyName,
            description,
            displayName);
    }

    private static string CreateDisplayName(
        string name,
        string? friendlyName,
        string? description)
    {
        if (friendlyName is not null &&
            description is not null &&
            !string.Equals(
                friendlyName,
                description,
                StringComparison.OrdinalIgnoreCase))
        {
            return $"{friendlyName} — {description}";
        }

        return friendlyName ?? description ?? name;
    }

    private static void EnsureUniqueDisplayNames(
        List<CaptureDeviceOption> options)
    {
        HashSet<string> duplicateDisplayNames = options
            .GroupBy(
                option => option.DisplayName,
                StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < options.Count; index++)
        {
            CaptureDeviceOption option = options[index];
            if (duplicateDisplayNames.Contains(option.DisplayName))
            {
                options[index] = option with
                {
                    DisplayName = $"{option.DisplayName} — {option.Name}"
                };
            }
        }
    }

    private CaptureDeviceOption? FindCaptureDevice(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return null;
        }

        return _captureDeviceOptions.FirstOrDefault(option =>
            string.Equals(
                option.Name,
                deviceName,
                StringComparison.Ordinal));
    }

    private static string? NormalizeDeviceText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private void ShowCaptureDeviceStatus(string message)
    {
        CaptureDeviceStatusText.Text = message;
        CaptureDeviceStatusText.Visibility = Visibility.Visible;
    }

    private void HideCaptureDeviceStatus()
    {
        CaptureDeviceStatusText.Text = string.Empty;
        CaptureDeviceStatusText.Visibility = Visibility.Collapsed;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void GitHubProjectLink_RequestNavigate(
        object sender,
        RequestNavigateEventArgs e)
    {
        OpenExternalTarget(e.Uri?.AbsoluteUri ?? GitHubProjectUrl);
        e.Handled = true;
    }

    private void OpenDataFolderButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            OpenExternalTarget(AppPaths.DataDirectory);
        }
        catch (Exception ex)
        {
            Log.Warning(
                ex,
                "Failed to create the settings and log directory. DataDirectory: {DataDirectory}",
                AppPaths.DataDirectory);
            ShowExternalTargetError(
                "設定・ログフォルダーを開けませんでした。",
                ex);
        }
    }

    private async void CheckForUpdatesButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_updateCheckCancellation is not null)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _updateCheckCancellation = cancellation;
        CheckForUpdatesButton.IsEnabled = false;
        CheckForUpdatesButton.Content = "確認中...";

        try
        {
            UpdateCheckResult result =
                await UpdateCheckService.CheckAsync(cancellation.Token);

            if (cancellation.IsCancellationRequested || !IsVisible)
            {
                return;
            }

            if (!result.IsSuccess)
            {
                if (result.Status != UpdateCheckStatus.Cancelled)
                {
                    ShowUpdateCheckDialog(
                        "更新情報を確認できませんでした。\n\n" +
                        "インターネット接続を確認して、\n" +
                        "しばらくしてからもう一度お試しください。");
                }

                return;
            }

            _currentConfig.LastSuccessfulUpdateCheckUtc = DateTime.UtcNow;

            if (result.IsUpdateAvailable &&
                result.LatestVersionText is { } latestVersionText)
            {
                _currentConfig.LastNotifiedVersion = latestVersionText;
            }

            SaveUpdateCheckMetadata();

            if (result.Status == UpdateCheckStatus.NoStableRelease)
            {
                ShowUpdateCheckDialog(
                    "現在、確認できる正式リリースはありません。");
                return;
            }

            if (result.IsUpdateAvailable &&
                result.LatestVersionText is { } latest &&
                result.ReleasePageUri is { } releasePageUri)
            {
                ShowUpdateCheckDialog(
                    "新しいバージョンがあります。",
                    result.CurrentVersionText,
                    latest,
                    releasePageUri,
                    "閉じる");
                return;
            }

            ShowUpdateCheckDialog(
                "現在のバージョンは最新版です。",
                result.CurrentVersionText);
        }
        catch (Exception ex)
        {
            Log.Warning(
                ex,
                "Unexpected failure during the manual update check");

            if (!cancellation.IsCancellationRequested && IsVisible)
            {
                ShowUpdateCheckDialog(
                    "更新情報を確認できませんでした。\n\n" +
                    "インターネット接続を確認して、\n" +
                    "しばらくしてからもう一度お試しください。");
            }
        }
        finally
        {
            bool wasCancelled = cancellation.IsCancellationRequested;
            if (ReferenceEquals(_updateCheckCancellation, cancellation))
            {
                _updateCheckCancellation = null;
            }

            cancellation.Dispose();

            if (!wasCancelled && IsVisible)
            {
                CheckForUpdatesButton.Content = "更新を確認";
                CheckForUpdatesButton.IsEnabled = true;
            }
        }
    }

    private void ShowUpdateCheckDialog(
        string messageText,
        string? currentVersionText = null,
        string? latestVersionText = null,
        Uri? releasePageUri = null,
        string secondaryButtonText = "閉じる")
    {
        var dialog = new UpdateAvailableWindow(
            messageText,
            currentVersionText,
            latestVersionText,
            releasePageUri,
            secondaryButtonText)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void SaveUpdateCheckMetadata()
    {
        try
        {
            ConfigManager.Save(_currentConfig);
        }
        catch (Exception ex)
        {
            Log.Warning(
                ex,
                "Failed to save update check metadata");
        }
    }

    private void OpenExternalTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warning(
                ex,
                "Failed to open an external target. Target: {Target}",
                target);
            ShowExternalTargetError(
                "リンクまたはフォルダーを開けませんでした。",
                ex);
        }
    }

    private void ShowExternalTargetError(string message, Exception ex)
    {
        MessageBox.Show(
            this,
            $"{message}\n\n{ex.Message}",
            "BPSR Chat Overlay",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string settingName })
        {
            return;
        }

        string currentColor = GetTemporaryColor(settingName);
        Color wpfColor =
            (Color)ColorConverter.ConvertFromString(currentColor);

        using var dialog = new System.Windows.Forms.ColorDialog
        {
            Color = System.Drawing.Color.FromArgb(
                wpfColor.R,
                wpfColor.G,
                wpfColor.B),
            FullOpen = true
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        System.Drawing.Color selectedColor = dialog.Color;
        byte alpha = settingName is
            nameof(AppConfig.MentionHighlightColor) or
            nameof(AppConfig.TalkHighlightBackgroundColor) or
            nameof(AppConfig.FieldBossAlarmHighlightColor) or
            "StatusMonitor.HighlightColor"
            ? wpfColor.A
            : byte.MaxValue;
        string colorText =
            $"#{alpha:X2}{selectedColor.R:X2}{selectedColor.G:X2}{selectedColor.B:X2}";

        SetTemporaryColor(settingName, colorText);
        UpdateColorPreviews();
    }

    private string GetTemporaryColor(string settingName)
    {
        return settingName switch
        {
            nameof(AppConfig.WorldChatTextColor) => _worldChatTextColor,
            nameof(AppConfig.ChannelChatTextColor) => _channelChatTextColor,
            nameof(AppConfig.PartyChatTextColor) => _partyChatTextColor,
            nameof(AppConfig.GuildChatTextColor) => _guildChatTextColor,
            nameof(AppConfig.NewbieChatTextColor) => _newbieChatTextColor,
            nameof(AppConfig.TalkChatTextColor) => _talkChatTextColor,
            nameof(AppConfig.ChatBackgroundColor) => _chatBackgroundColor,
            nameof(AppConfig.MenuBackgroundColor) => _menuBackgroundColor,
            nameof(AppConfig.MentionHighlightColor) =>
                _mentionHighlightColor,
            nameof(AppConfig.ChatTextShadowColor) =>
                _chatTextShadowColor,
            nameof(AppConfig.TalkHighlightBackgroundColor) =>
                _talkHighlightBackgroundColor,
            nameof(AppConfig.FieldBossAlarmTextColor) =>
                _fieldBossAlarmTextColor,
            nameof(AppConfig.FieldBossAlarmHighlightColor) =>
                _fieldBossAlarmHighlightColor,
            "StatusMonitor.BackgroundColor" => _statusMonitorDraft.BackgroundColor,
            "StatusMonitor.LabelColor" => _statusMonitorDraft.LabelColor,
            "StatusMonitor.ValueColor" => _statusMonitorDraft.ValueColor,
            "StatusMonitor.HighlightColor" => _statusMonitorDraft.HighlightColor,
            _ => ChatColors.DefaultChatTextColor
        };
    }

    private void SetTemporaryColor(string settingName, string colorText)
    {
        switch (settingName)
        {
            case nameof(AppConfig.WorldChatTextColor):
                _worldChatTextColor = colorText;
                break;
            case nameof(AppConfig.ChannelChatTextColor):
                _channelChatTextColor = colorText;
                break;
            case nameof(AppConfig.PartyChatTextColor):
                _partyChatTextColor = colorText;
                break;
            case nameof(AppConfig.GuildChatTextColor):
                _guildChatTextColor = colorText;
                break;
            case nameof(AppConfig.NewbieChatTextColor):
                _newbieChatTextColor = colorText;
                break;
            case nameof(AppConfig.TalkChatTextColor):
                _talkChatTextColor = colorText;
                break;
            case nameof(AppConfig.ChatBackgroundColor):
                _chatBackgroundColor = colorText;
                break;
            case nameof(AppConfig.MenuBackgroundColor):
                _menuBackgroundColor = colorText;
                break;
            case nameof(AppConfig.MentionHighlightColor):
                _mentionHighlightColor = colorText;
                break;
            case nameof(AppConfig.ChatTextShadowColor):
                _chatTextShadowColor = colorText;
                break;
            case nameof(AppConfig.TalkHighlightBackgroundColor):
                _talkHighlightBackgroundColor = colorText;
                break;
            case nameof(AppConfig.FieldBossAlarmTextColor):
                _fieldBossAlarmTextColor = colorText;
                break;
            case nameof(AppConfig.FieldBossAlarmHighlightColor):
                _fieldBossAlarmHighlightColor = colorText;
                break;
            case "StatusMonitor.BackgroundColor":
                _statusMonitorDraft.BackgroundColor = colorText;
                break;
            case "StatusMonitor.LabelColor":
                _statusMonitorDraft.LabelColor = colorText;
                break;
            case "StatusMonitor.ValueColor":
                _statusMonitorDraft.ValueColor = colorText;
                break;
            case "StatusMonitor.HighlightColor":
                _statusMonitorDraft.HighlightColor = colorText;
                break;
        }
    }

    private void UpdateColorPreviews()
    {
        SetPreviewColor(StatusMonitorBackgroundColorPreview, _statusMonitorDraft.BackgroundColor);
        SetPreviewColor(StatusMonitorLabelColorPreview, _statusMonitorDraft.LabelColor);
        SetPreviewColor(StatusMonitorValueColorPreview, _statusMonitorDraft.ValueColor);
        SetPreviewColor(StatusMonitorHighlightColorPreview, _statusMonitorDraft.HighlightColor);
        SetPreviewColor(WorldChatTextColorPreview, _worldChatTextColor);
        SetPreviewColor(ChannelChatTextColorPreview, _channelChatTextColor);
        SetPreviewColor(PartyChatTextColorPreview, _partyChatTextColor);
        SetPreviewColor(GuildChatTextColorPreview, _guildChatTextColor);
        SetPreviewColor(NewbieChatTextColorPreview, _newbieChatTextColor);
        SetPreviewColor(TalkChatTextColorPreview, _talkChatTextColor);
        SetPreviewColor(ChatBackgroundColorPreview, _chatBackgroundColor);
        SetPreviewColor(MenuBackgroundColorPreview, _menuBackgroundColor);
        SetPreviewColor(
            MentionHighlightColorPreview,
            _mentionHighlightColor);
        SetPreviewColor(
            AppearanceMentionHighlightColorPreview,
            _mentionHighlightColor);
        SetPreviewColor(
            ChatTextShadowColorPreview,
            _chatTextShadowColor);
        SetPreviewColor(
            TalkHighlightBackgroundColorPreview,
            _talkHighlightBackgroundColor);
        SetPreviewColor(
            AppearanceTalkHighlightBackgroundColorPreview,
            _talkHighlightBackgroundColor);
        SetPreviewColor(
            FieldBossAlarmTextColorPreview,
            _fieldBossAlarmTextColor);
        SetPreviewColor(
            AppearanceFieldBossAlarmTextColorPreview,
            _fieldBossAlarmTextColor);
        SetPreviewColor(
            FieldBossAlarmHighlightColorPreview,
            _fieldBossAlarmHighlightColor);
        SetPreviewColor(
            AppearanceFieldBossAlarmHighlightColorPreview,
            _fieldBossAlarmHighlightColor);
    }

    private static void SetPreviewColor(Border preview, string colorText)
    {
        preview.Background = ChatColors.CreateBrush(
            colorText,
            ChatColors.DefaultChatTextColor);
    }

    private static string NormalizeColorText(
        string? colorText,
        string fallbackColor)
    {
        if (string.IsNullOrWhiteSpace(colorText))
        {
            return fallbackColor;
        }

        try
        {
            Color color =
                (Color)ColorConverter.ConvertFromString(colorText);
            return
                $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
        }
        catch
        {
            return fallbackColor;
        }
    }

    private void BrowseMentionSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = CreateSoundFileDialog();

        if (dialog.ShowDialog(this) == true)
        {
            MentionSoundFilePathTextBox.Text =
                Path.GetFullPath(dialog.FileName);
        }
    }

    private void ClearMentionSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        MentionSoundFilePathTextBox.Text = string.Empty;
    }

    private void TestMentionSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _notificationTestSoundPlayer.Play(
            MentionSoundFilePathTextBox.Text);
    }

    private static Microsoft.Win32.OpenFileDialog CreateSoundFileDialog()
    {
        return new Microsoft.Win32.OpenFileDialog
        {
            Filter =
                "音声ファイル (*.wav;*.mp3)|*.wav;*.mp3|" +
                "WAVファイル (*.wav)|*.wav|" +
                "MP3ファイル (*.mp3)|*.mp3|" +
                "すべてのファイル (*.*)|*.*"
        };
    }

    private void BrowseTalkSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = CreateSoundFileDialog();

        if (dialog.ShowDialog(this) == true)
        {
            TalkSoundFilePathTextBox.Text =
                Path.GetFullPath(dialog.FileName);
        }
    }

    private void ClearTalkSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        TalkSoundFilePathTextBox.Text = string.Empty;
    }

    private void TestTalkSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _notificationTestSoundPlayer.Play(
            TalkSoundFilePathTextBox.Text);
    }

    private void BrowseFieldBossAlarmSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = CreateSoundFileDialog();

        if (dialog.ShowDialog(this) == true)
        {
            FieldBossAlarmSoundFilePathTextBox.Text =
                Path.GetFullPath(dialog.FileName);
        }
    }

    private void ClearFieldBossAlarmSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        FieldBossAlarmSoundFilePathTextBox.Text = string.Empty;
    }

    private void TestFieldBossAlarmSoundButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _notificationTestSoundPlayer.Play(
            FieldBossAlarmSoundFilePathTextBox.Text);
    }

    protected override void OnClosed(EventArgs e)
    {
        _updateCheckCancellation?.Cancel();
        _notificationTestSoundPlayer.Dispose();
        base.OnClosed(e);
    }

    private sealed record BuildStatusOption(int Id, string Name)
    {
        public override string ToString()
        {
            return Name;
        }
    }

    private sealed record BuildStatusClassOption(
        string Name,
        IReadOnlyList<int> TalentIds)
    {
        public override string ToString()
        {
            return Name;
        }
    }

    private sealed record BuildStatusRegistrationRow(
        int TalentId,
        int CultivateAreaId,
        string DisplayText);
}
