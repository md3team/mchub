using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MChub.Core.Social;
using MChub.Services;

namespace MChub.Pages;

/// <summary>好友请求行。</summary>
public sealed record RequestRow(Guid Id, string Display);

/// <summary>好友行。</summary>
public sealed record FriendRow(Guid Id, string Display, Guid UserId);

public sealed partial class CommunityPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly ObservableCollection<RequestRow> _requests = new();
    private readonly ObservableCollection<FriendRow> _friends = new();
    private readonly ObservableCollection<string> _chat = new();

    private Guid _chatUserId;
    private string _chatName = string.Empty;

    public CommunityPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        RequestsList.ItemsSource = _requests;
        FriendsList.ItemsSource = _friends;
        ChatList.ItemsSource = _chat;
        ServerUrlBox.Text = _services.Config.ServerBaseUrl;
        _services.Server.BaseUrl = _services.Config.ServerBaseUrl;
        RefreshUi();

        if (_services.HubUser is not null)
        {
            await RefreshFriendsAsync();
        }
    }

    private void RefreshUi()
    {
        var user = _services.HubUser;
        HubStatusText.Text = _services.HubAccountSummary();
        LoginPanel.Visibility = user is null ? Visibility.Visible : Visibility.Collapsed;
        ProfilePanel.Visibility = user is null ? Visibility.Collapsed : Visibility.Visible;
        FriendsCard.Visibility = user is null ? Visibility.Collapsed : Visibility.Visible;
        PageSubtitleText.Text = user is null
            ? "登录 MChub 平台账号后可以添加好友、私聊。内测服务器：" + _services.Config.ServerBaseUrl
            : "已登录：" + user.Username + " · " + user.Email;

        if (user is not null)
        {
            ProfileNameText.Text = user.Username + "（Lv." + user.Level + "）";
            ProfileMetaText.Text = "邮箱：" + user.Email + " · 经验：" + user.Experience;
        }
        else
        {
            _chat.Clear();
            ChatCard.Visibility = Visibility.Collapsed;
        }
    }

    private bool ApplyServerAddress()
    {
        var url = (ServerUrlBox.Text ?? string.Empty).Trim();
        if (url.Length == 0)
        {
            Show("请填写服务器地址。", InfoBarSeverity.Warning);
            return false;
        }

        _services.Config.ServerBaseUrl = url;
        _services.Server.BaseUrl = url;
        _services.SaveConfig();
        return true;
    }

    private async void OnLoginClick(object sender, RoutedEventArgs e)
    {
        if (!ApplyServerAddress()) return;

        var email = EmailBox.Text?.Trim() ?? string.Empty;
        var password = PasswordBox.Password;
        if (email.Length == 0 || password.Length == 0)
        {
            Show("请输入邮箱和密码。", InfoBarSeverity.Warning);
            return;
        }

        SetBusy(true);
        try
        {
            var auth = await _services.Server.LoginAsync(email, password);
            _services.ApplyHubAuth(auth);
            RefreshUi();
            (App.Instance.MainWindow as MainWindow)?.RefreshStatusBar();
            await RefreshFriendsAsync();
            Show("登录成功：" + auth.User.Username + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("登录失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnRegisterClick(object sender, RoutedEventArgs e)
    {
        if (!ApplyServerAddress()) return;

        var email = EmailBox.Text?.Trim() ?? string.Empty;
        var username = UsernameBox.Text?.Trim() ?? string.Empty;
        var password = PasswordBox.Password;
        if (email.Length == 0 || username.Length == 0 || password.Length == 0)
        {
            Show("注册需要邮箱、用户名和密码。", InfoBarSeverity.Warning);
            return;
        }

        SetBusy(true);
        try
        {
            var auth = await _services.Server.RegisterAsync(email, username, password);
            _services.ApplyHubAuth(auth);
            RefreshUi();
            (App.Instance.MainWindow as MainWindow)?.RefreshStatusBar();
            await RefreshFriendsAsync();
            Show("注册并登录成功：" + auth.User.Username + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("注册失败：" + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnRefreshProfileClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var user = await _services.Server.MeAsync();
            _services.UpdateHubUser(user);
            RefreshUi();
            (App.Instance.MainWindow as MainWindow)?.RefreshStatusBar();
            Show("资料已刷新。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("刷新资料失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OnLogoutClick(object sender, RoutedEventArgs e)
    {
        _services.ClearHubAccount();
        RefreshUi();
        (App.Instance.MainWindow as MainWindow)?.RefreshStatusBar();
        Show("已退出平台账号。", InfoBarSeverity.Informational);
    }

    private async void OnRefreshFriendsClick(object sender, RoutedEventArgs e)
    {
        await RefreshFriendsAsync();
    }

    private async Task RefreshFriendsAsync()
    {
        if (_services.HubUser is null) return;

        try
        {
            var friends = await _services.Server.GetFriendsAsync();
            var requests = await _services.Server.GetFriendRequestsAsync();

            _friends.Clear();
            foreach (var friend in friends)
            {
                _friends.Add(new FriendRow(
                    friend.Id,
                    friend.Username + " · Lv." + friend.Level + " · " + (friend.Online ? "在线" : "离线"),
                    friend.Id));
            }

            _requests.Clear();
            foreach (var request in requests)
            {
                _requests.Add(new RequestRow(
                    request.Id,
                    request.FromUsername + " 请求加你为好友（" + request.CreatedAt.ToLocalTime().ToString("MM-dd HH:mm") + "）"));
            }

            FriendsEmptyText.Visibility = friends.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RequestsEmptyText.Visibility = requests.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (ServerException ex) when (ex.StatusCode == 401)
        {
            _services.ClearHubAccount();
            RefreshUi();
            Show("登录已失效，请重新登录。", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            Show("加载好友失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnAddFriendClick(object sender, RoutedEventArgs e)
    {
        var username = (FriendNameBox.Text ?? string.Empty).Trim();
        if (username.Length == 0)
        {
            Show("请输入对方用户名。", InfoBarSeverity.Warning);
            return;
        }

        try
        {
            await _services.Server.SendFriendRequestAsync(username);
            FriendNameBox.Text = string.Empty;
            await RefreshFriendsAsync();
            Show("好友请求已发送给 " + username + "。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("发送好友请求失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnAcceptRequestClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not RequestRow row) return;

        try
        {
            await _services.Server.AcceptFriendRequestAsync(row.Id);
            await RefreshFriendsAsync();
            Show("已接受好友请求。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("接受好友请求失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnRemoveFriendClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not FriendRow row) return;

        var confirm = new ContentDialog
        {
            Title = "删除好友",
            Content = "确定从好友列表中移除「" + row.Display + "」吗？",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            await _services.Server.RemoveFriendAsync(row.UserId);
            await RefreshFriendsAsync();
            Show("已删除好友。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Show("删除好友失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnChatClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not FriendRow row) return;

        _chatUserId = row.UserId;
        _chatName = row.Display.Split('·')[0].Trim();
        ChatTitleText.Text = "与 " + _chatName + " 私聊";
        ChatCard.Visibility = Visibility.Visible;
        await RefreshChatAsync();
    }

    private async Task RefreshChatAsync()
    {
        if (_chatUserId == Guid.Empty) return;

        try
        {
            var messages = await _services.Server.GetMessagesAsync(_chatUserId);
            var myId = _services.HubUser?.Id;
            _chat.Clear();
            foreach (var message in messages)
            {
                var who = message.FromUserId == myId ? "我" : _chatName;
                _chat.Add(who + "：" + message.Text);
            }

            if (_chat.Count > 0)
            {
                ChatList.ScrollIntoView(_chat[^1]);
            }
        }
        catch (Exception ex)
        {
            Show("加载消息失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnRefreshChatClick(object sender, RoutedEventArgs e)
    {
        await RefreshChatAsync();
    }

    private async void OnSendMessageClick(object sender, RoutedEventArgs e)
    {
        if (_chatUserId == Guid.Empty)
        {
            Show("请先选择一个好友。", InfoBarSeverity.Warning);
            return;
        }

        var text = (ChatBox.Text ?? string.Empty).Trim();
        if (text.Length == 0) return;

        try
        {
            await _services.Server.SendMessageAsync(_chatUserId, text);
            ChatBox.Text = string.Empty;
            await RefreshChatAsync();
        }
        catch (Exception ex)
        {
            Show("发送失败：" + ex.Message, InfoBarSeverity.Error);
        }
    }

    private void SetBusy(bool busy)
    {
        LoginButton.IsEnabled = !busy;
        RegisterButton.IsEnabled = !busy;
    }

    private void Show(string message, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = message;
        MessageBar.IsOpen = true;
    }
}
