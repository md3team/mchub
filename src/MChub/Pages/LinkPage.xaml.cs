using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Social;
using MChub.Services;
using Windows.ApplicationModel.DataTransfer;

namespace MChub.Pages;

/// <summary>大厅房间行。</summary>
public sealed record RoomRow(Guid Id, string Display, string Detail, bool HasPassword);

public sealed partial class LinkPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly ObservableCollection<RoomRow> _rooms = new();
    private readonly DispatcherTimer _heartbeat = new() { Interval = TimeSpan.FromSeconds(30) };

    private Guid _currentRoomId = Guid.Empty;
    private string? _currentGameAddress;

    public LinkPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        _heartbeat.Tick += OnHeartbeatTick;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        RoomList.ItemsSource = _rooms;
        _services.Server.BaseUrl = _services.Config.ServerBaseUrl;
        UpdateSubtitle();
        await RefreshRoomsAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _heartbeat.Stop();
    }

    private void UpdateSubtitle()
    {
        var user = _services.HubUser;
        SubtitleText.Text = user is null
            ? "请先在「社区」页登录 MChub 平台账号，然后创建或加入房间。内测服务器：" + _services.Config.ServerBaseUrl
            : "已登录：" + user.Username + " · 内测服务器：" + _services.Config.ServerBaseUrl;
    }

    private string AccountMode()
        => string.Equals(_services.Config.AccountMode, "microsoft", StringComparison.OrdinalIgnoreCase)
            ? "microsoft"
            : "offline";

    private static string ModeLabel(string mode) => mode switch
    {
        "friend" => "仅好友",
        "password" => "暗号",
        _ => "公开",
    };

    private async Task RefreshRoomsAsync()
    {
        if (_services.HubUser is null)
        {
            _rooms.Clear();
            EmptyRoomsText.Visibility = Visibility.Visible;
            EmptyRoomsText.Text = "登录后才能查看和加入房间。";
            Show("请先到「社区」页登录 MChub 平台账号。", InfoBarSeverity.Warning);
            return;
        }

        try
        {
            var rooms = await _services.Server.GetRoomsAsync("public");
            _rooms.Clear();
            foreach (var room in rooms)
            {
                var detail = ModeLabel(room.Mode)
                    + " · " + room.MemberCount + "/" + room.MaxPlayers
                    + (room.VerifyOfficial ? " · 仅正版" : string.Empty)
                    + (room.HasPassword ? " · 暗号" : string.Empty)
                    + " · 房主 " + room.OwnerName;
                _rooms.Add(new RoomRow(room.Id, room.Name, detail, room.HasPassword));
            }

            EmptyRoomsText.Visibility = _rooms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyRoomsText.Text = "暂无公开房间，创建一个吧。";
        }
        catch (Exception ex)
        {
            Show("加载房间失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnRefreshRoomsClick(object sender, RoutedEventArgs e)
    {
        await RefreshRoomsAsync();
    }

    private void OnRoomModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RoomPasswordBox is null) return;
        RoomPasswordBox.Visibility = RoomModeBox.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnCreateRoomClick(object sender, RoutedEventArgs e)
    {
        if (_services.HubUser is null)
        {
            Show("请先到「社区」页登录 MChub 平台账号。", InfoBarSeverity.Warning);
            return;
        }

        var name = RoomNameBox.Text?.Trim() ?? string.Empty;
        if (name.Length < 2 || name.Length > 32)
        {
            Show("房间名需要 2-32 个字符。", InfoBarSeverity.Warning);
            return;
        }

        var mode = RoomModeBox.SelectedIndex switch
        {
            1 => "friend",
            2 => "password",
            _ => "public",
        };

        var password = RoomPasswordBox.Password;
        if (mode == "password" && (password.Length < 4 || password.Length > 32))
        {
            Show("暗号房间需要 4-32 位暗号。", InfoBarSeverity.Warning);
            return;
        }

        var gameAddress = GameAddressBox.Text?.Trim();
        SetBusy(true);
        try
        {
            var detail = await _services.Server.CreateRoomAsync(
                name,
                mode,
                mode == "password" ? password : null,
                VerifyOfficialSwitch.IsOn,
                8,
                string.IsNullOrWhiteSpace(gameAddress) ? null : gameAddress,
                AccountMode());
            SetCurrentRoom(detail);
            await RefreshRoomsAsync();
            Show("房间已创建：" + detail.Room.Name + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("创建房间失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnJoinRoomClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not Guid roomId) return;
        if (_services.HubUser is null)
        {
            Show("请先到「社区」页登录 MChub 平台账号。", InfoBarSeverity.Warning);
            return;
        }

        var row = _rooms.FirstOrDefault(r => r.Id == roomId);
        string? password = null;
        if (row?.HasPassword == true)
        {
            var input = new PasswordBox { PlaceholderText = "房间暗号" };
            var dialog = new ContentDialog
            {
                Title = "输入房间暗号",
                Content = input,
                PrimaryButtonText = "加入",
                CloseButtonText = "取消",
                XamlRoot = XamlRoot,
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            password = input.Password;
        }

        SetBusy(true);
        try
        {
            var detail = await _services.Server.JoinRoomAsync(roomId, password, AccountMode());
            SetCurrentRoom(detail);
            Show("已加入房间：" + detail.Room.Name + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("加入失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetCurrentRoom(RoomDetail detail)
    {
        _currentRoomId = detail.Room.Id;
        _currentGameAddress = detail.Room.GameAddress;
        var isOwner = _services.HubUser?.Id == detail.Room.OwnerId;

        CurrentRoomCard.Visibility = Visibility.Visible;
        CurrentRoomTitle.Text = detail.Room.Name + "（" + ModeLabel(detail.Room.Mode) + "）";
        CurrentRoomDetail.Text = "房主：" + detail.Room.OwnerName
            + " · " + detail.Members.Count + "/" + detail.Room.MaxPlayers
            + (detail.Room.VerifyOfficial ? " · 仅正版" : string.Empty);
        GameAddressText.Text = string.IsNullOrWhiteSpace(detail.Room.GameAddress)
            ? "游戏地址：未填写（可在创建时补充）"
            : "游戏地址：" + detail.Room.GameAddress;
        CurrentMembersText.Text = "成员：" + FormatMembers(detail.Members);
        CopyAddressButton.IsEnabled = !string.IsNullOrWhiteSpace(detail.Room.GameAddress);
        CloseRoomButton.Visibility = isOwner ? Visibility.Visible : Visibility.Collapsed;

        _heartbeat.Start();
    }

    private static string FormatMembers(IReadOnlyList<RoomMemberInfo> members)
        => members.Count == 0
            ? "暂无成员"
            : string.Join("、", members.Select(m => m.Username + (m.Online ? string.Empty : "（离线）")));

    private async Task RefreshCurrentRoomAsync()
    {
        if (_currentRoomId == Guid.Empty) return;

        try
        {
            var detail = await _services.Server.GetRoomAsync(_currentRoomId);
            SetCurrentRoom(detail);
        }
        catch (Exception ex)
        {
            Show("刷新房间失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnHeartbeatTick(object? sender, object e)
    {
        if (_currentRoomId == Guid.Empty || _services.HubUser is null) return;

        try
        {
            await _services.Server.HeartbeatRoomAsync(_currentRoomId);
            await RefreshCurrentRoomAsync();
        }
        catch
        {
            // 心跳失败不打断界面，下次再试。
        }
    }

    private async void OnLeaveRoomClick(object sender, RoutedEventArgs e)
    {
        if (_currentRoomId == Guid.Empty) return;

        SetBusy(true);
        try
        {
            await _services.Server.LeaveRoomAsync(_currentRoomId);
            ResetCurrentRoom();
            await RefreshRoomsAsync();
            Show("已离开房间。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("离开失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnCloseRoomClick(object sender, RoutedEventArgs e)
    {
        if (_currentRoomId == Guid.Empty) return;

        var dialog = new ContentDialog
        {
            Title = "关闭房间",
            Content = "关闭后房间会从大厅消失，成员将全部被移除。",
            PrimaryButtonText = "关闭",
            CloseButtonText = "取消",
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        SetBusy(true);
        try
        {
            await _services.Server.CloseRoomAsync(_currentRoomId);
            ResetCurrentRoom();
            await RefreshRoomsAsync();
            Show("房间已关闭。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("关闭失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnCopyAddressClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentGameAddress)) return;

        var data = new DataPackage();
        data.SetText(_currentGameAddress);
        Clipboard.SetContent(data);
        Show("游戏地址已复制到剪贴板：" + _currentGameAddress, InfoBarSeverity.Success);
    }

    private void ResetCurrentRoom()
    {
        _currentRoomId = Guid.Empty;
        _currentGameAddress = null;
        _heartbeat.Stop();
        CurrentRoomCard.Visibility = Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        CreateRoomButton.IsEnabled = !busy;
        RefreshRoomsButton.IsEnabled = !busy;
    }

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}
