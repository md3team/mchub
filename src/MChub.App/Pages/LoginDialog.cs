using System.Text.Json;
using MChub.Desktop;

namespace MChub.App.Pages;

/// <summary>原生登录/注册对话框（仅连接官方服务器）。v9.2：注册需要邀请码（一次性，注册成功即失效）。</summary>
public sealed class LoginDialog : Form
{
    private readonly MainForm _host;
    private readonly UiInput _email, _pwd, _user, _invite;
    private readonly UiButton _tabLogin, _tabRegister, _submit, _cancel;
    private readonly Label _err;
    private readonly Label _emailLabel, _pwdLabel, _userLabel, _inviteLabel, _inviteHint, _title, _sub, _serverHint;
    private bool _register;
    private bool _busy;

    public bool LoggedIn { get; private set; }

    public LoginDialog(MainForm host)
    {
        _host = host;
        var p = ThemeManager.Pal;
        Text = "MChub · 登录";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 464);
        BackColor = p.Card;
        Font = Ui.F(10f);
        Icon = AppIcon.WindowIcon();

        _title = new Label { Text = I18n.T("login.title"), Font = Ui.F(16f, true), ForeColor = p.Text, AutoSize = false, Location = new Point(28, 20), Size = new Size(400, 34), UseMnemonic = false };
        _sub = new Label { Text = I18n.T("login.sub"), Font = Ui.F(9.2f), ForeColor = p.Muted, AutoSize = false, Location = new Point(28, 56), Size = new Size(400, 22), UseMnemonic = false };
        Controls.Add(_title); Controls.Add(_sub);

        _tabLogin = new UiButton(I18n.T("login.login"), "", UiKind.Soft, 32, 78) { Location = new Point(28, 90), Size = new Size(78, 32) };
        _tabRegister = new UiButton(I18n.T("login.register"), "", UiKind.Ghost, 32, 78) { Location = new Point(112, 90), Size = new Size(78, 32) };
        _tabLogin.Click += (_, _) => SetMode(false);
        _tabRegister.Click += (_, _) => SetMode(true);
        Controls.Add(_tabLogin); Controls.Add(_tabRegister);

        _emailLabel = new Label { Text = I18n.T("login.email"), ForeColor = p.Muted, Font = Ui.F(9f), AutoSize = true, Location = new Point(28, 138), UseMnemonic = false };
        Controls.Add(_emailLabel);
        _email = new UiInput("you@example.com", 38, false, 404) { Location = new Point(28, 160), Size = new Size(404, 38) };
        Controls.Add(_email);

        _pwdLabel = new Label { Text = I18n.T("login.password"), ForeColor = p.Muted, Font = Ui.F(9f), AutoSize = true, Location = new Point(28, 210), UseMnemonic = false };
        Controls.Add(_pwdLabel);
        _pwd = new UiInput(I18n.T("login.passwordPlaceholder"), 38, true, 404) { Location = new Point(28, 232), Size = new Size(404, 38) };
        Controls.Add(_pwd);

        _userLabel = new Label { Text = I18n.T("login.usernameLabel"), ForeColor = p.Muted, Font = Ui.F(9f), AutoSize = true, Location = new Point(28, 282), Visible = false, UseMnemonic = false };
        _user = new UiInput(I18n.T("login.usernamePlaceholder"), 38, false, 404) { Location = new Point(28, 304), Size = new Size(404, 38), Visible = false };
        Controls.Add(_userLabel); Controls.Add(_user);

        // v9.2：注册邀请码（仅注册模式显示；一次性，注册成功即失效）
        _inviteLabel = new Label { Text = I18n.T("login.inviteLabel"), ForeColor = p.Muted, Font = Ui.F(9f), AutoSize = true, Location = new Point(28, 354), Visible = false, UseMnemonic = false };
        _invite = new UiInput(I18n.T("login.invitePlaceholder"), 38, false, 404) { Location = new Point(28, 376), Size = new Size(404, 38), Visible = false };
        _inviteHint = new Label { Text = I18n.T("login.inviteHint"), ForeColor = p.Muted, Font = Ui.F(8.4f), AutoSize = false, Location = new Point(28, 418), Size = new Size(404, 20), Visible = false, UseMnemonic = false };
        Controls.Add(_inviteLabel); Controls.Add(_invite); Controls.Add(_inviteHint);

        var saved = App.Store.Accounts.FirstOrDefault(a => a.Email.Equals(App.Store.ActiveEmail, StringComparison.OrdinalIgnoreCase))
                    ?? App.Store.Accounts.FirstOrDefault(a => a.Remember);
        _email.Value = saved?.Email ?? App.Store.ActiveEmail ?? "";

        _serverHint = new Label
        {
            Text = I18n.T("login.serverLockedHint") + "  " + ServerConfig.OfficialServerUrl,
            ForeColor = p.Muted, Font = Ui.F(9f), AutoSize = false, Location = new Point(28, 300), Size = new Size(404, 22), UseMnemonic = false,
        };
        Controls.Add(_serverHint);

        _err = new Label { ForeColor = p.Danger, Font = Ui.F(9f), AutoSize = false, Location = new Point(28, 326), Size = new Size(404, 34), UseMnemonic = false };
        Controls.Add(_err);

        _submit = new UiButton(I18n.T("login.login"), "login", UiKind.Primary, 42, 404) { Location = new Point(28, 368), Size = new Size(404, 42) };
        _submit.Click += async (_, _) => await SubmitAsync();
        Controls.Add(_submit);

        _cancel = new UiButton(I18n.T("common.cancel"), "", UiKind.Ghost, 30, 80) { Location = new Point(28 + 404 - 80, 420), Size = new Size(80, 30) };
        _cancel.Click += (_, _) => Close();
        Controls.Add(_cancel);

        _pwd.Submitted += async (_, _) => await SubmitAsync();
        _user.Submitted += async (_, _) => await SubmitAsync();
        _invite.Submitted += async (_, _) => await SubmitAsync();
        _email.Submitted += (_, _) => _pwd.Box.Focus();
        Shown += (_, _) => { if (string.IsNullOrEmpty(_email.Value)) _email.Box.Focus(); else _pwd.Box.Focus(); };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        SetMode(false);
    }

    private void SetMode(bool register)
    {
        _register = register;
        _title.Text = register ? I18n.T("login.registerTitle") : I18n.T("login.title");
        _submit.Text = register ? I18n.T("login.register") : I18n.T("login.login");
        _submit.Invalidate();
        _err.Text = "";

        _userLabel.Visible = register;
        _user.Visible = register;
        _inviteLabel.Visible = register;
        _invite.Visible = register;
        _inviteHint.Visible = register;

        // 注册模式多出 用户名 + 邀请码 两行：对话框加高并重新居中（若已显示）
        var h = register ? 602 : 464;
        if (ClientSize.Height != h)
        {
            if (Visible)
            {
                var center = new Point(Left + Width / 2, Top + Height / 2);
                ClientSize = new Size(460, h);
                Location = new Point(center.X - Width / 2, center.Y - Height / 2);
            }
            else
            {
                ClientSize = new Size(460, h);
            }
        }

        if (register)
        {
            _serverHint.Location = new Point(28, 448);
            _err.Location = new Point(28, 472);
            _submit.Location = new Point(28, 510);
            _cancel.Location = new Point(28 + 404 - 80, 560);
        }
        else
        {
            _serverHint.Location = new Point(28, 300);
            _err.Location = new Point(28, 326);
            _submit.Location = new Point(28, 368);
            _cancel.Location = new Point(28 + 404 - 80, 420);
        }
    }

    private async Task SubmitAsync()
    {
        if (_busy) return;
        _err.Text = "";
        var email = _email.Value.Trim();
        var pwd = _pwd.Value;
        var username = _user.Value.Trim();
        var invite = _invite.Value.Trim().ToUpperInvariant();
        if (email.Length == 0) { _err.Text = I18n.T("login.needEmail"); return; }
        if (pwd.Length == 0) { _err.Text = I18n.T("login.needPassword"); return; }
        if (_register && invite.Length == 0) { _err.Text = I18n.T("login.needInvite"); return; }
        _busy = true;
        _submit.Busy = true; _submit.Enabled = false; _submit.Text = I18n.T("login.working"); _submit.Invalidate();
        try
        {
            JsonElement res;
            if (_register)
            {
                res = await App.Api.SendAsync(HttpMethod.Post, "api/auth/register", new { email, password = pwd, username, inviteCode = invite }, auth: false, timeoutMs: 15000);
            }
            else
            {
                res = await App.Api.SendAsync(HttpMethod.Post, "api/auth/login", new { email, password = pwd }, auth: false, timeoutMs: 15000);
            }
            var token = res.Str("accessToken", res.Str("access_token", ""));
            var refresh = res.Str("refreshToken", res.Str("refresh_token", ""));
            var userEl = res.Get("user") ?? (res.Get("data") is { } d ? d.Get("user") ?? d : res);
            var user = AuthUser.From(userEl);
            if (string.IsNullOrEmpty(token)) throw new ApiException(500, I18n.T("login.failed"));
            App.Api.Token = token;
            App.Api.RefreshToken = refresh;
            App.ApplyUser(user);

            // 保存记住的账号
            var acc = App.Store.Accounts.FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (acc is null) { acc = new SavedAccount { Email = email }; App.Store.Accounts.Add(acc); }
            acc.Email = email; acc.Username = user.Username; acc.Token = token; acc.RefreshToken = refresh; acc.Remember = true;
            App.Store.ActiveEmail = email;
            App.Store.BootAutoLogin = true;

            // 拉取云端设置
            try
            {
                var s = await App.Api.SendAsync(HttpMethod.Get, "api/me/settings");
                var sd = s.Get("data") ?? s;
                if (sd.ValueKind == JsonValueKind.Object)
                {
                    var st = App.Store.Settings;
                    var lang = sd.Str("language", ""); if (I18n.IsValid(lang)) st.Language = lang;
                    var theme = sd.Str("themeColor", ""); if (ThemeManager.Find(theme) is not null) st.ThemeColor = theme;
                    var bg = sd.Str("backgroundId", ""); if (bg.Length > 0) st.BackgroundId = bg;
                    st.ShowTerms = sd.Bool("showTerms", st.ShowTerms);
                    st.NewsEmail = sd.Bool("newsEmail", st.NewsEmail);
                    st.ShowReligionTerms = sd.Bool("showReligionTerms", st.ShowReligionTerms);
                    var iso = sd.Str("versionIsolation", ""); if (iso.Length > 0) st.VersionIsolation = iso;
                    st.DownloadSpeedLimitKb = sd.Int("downloadSpeedLimitKb", st.DownloadSpeedLimitKb);
                    st.MemoryGb = sd.Dbl("memoryGb", st.MemoryGb);
                    st.Signature = sd.Str("signature", st.Signature);
                }
            }
            catch { }
            App.SaveLocal();
            App.ApplyLocalSettingsToConfig();
            App.RaiseSettings();
            LoggedIn = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ApiException ex)
        {
            _err.Text = ex.Message.Length > 0 ? ex.Message : I18n.T("login.failed");
        }
        catch (Exception ex)
        {
            _err.Text = I18n.T("err.network") + " (" + ex.Message + ")";
        }
        finally
        {
            _busy = false;
            _submit.Busy = false; _submit.Enabled = true; _submit.Text = _register ? I18n.T("login.register") : I18n.T("login.login"); _submit.Invalidate();
        }
    }
}
