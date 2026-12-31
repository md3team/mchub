using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MChub.Core.Social;

/// <summary>服务端返回的账号资料。</summary>
public sealed record ServerUser(
    Guid Id,
    string Email,
    string Username,
    int Level,
    int Experience);

/// <summary>注册 / 登录 / 刷新后的会话。</summary>
public sealed record ServerAuth(
    string AccessToken,
    string RefreshToken,
    ServerUser User);

/// <summary>好友条目。</summary>
public sealed record ServerFriend(Guid Id, string Username, int Level, bool Online);

/// <summary>待处理的好友请求。</summary>
public sealed record ServerFriendRequest(Guid Id, Guid FromUserId, string FromUsername, DateTimeOffset CreatedAt);

/// <summary>私聊消息。</summary>
public sealed record ServerMessage(Guid Id, Guid FromUserId, string Text, DateTimeOffset SentAt, bool Read);

/// <summary>联机房间信息。</summary>
public sealed record RoomInfo(
    Guid Id,
    string Name,
    string Mode,
    bool VerifyOfficial,
    int MaxPlayers,
    string? GameAddress,
    Guid OwnerId,
    string OwnerName,
    int MemberCount,
    bool HasPassword,
    DateTimeOffset CreatedAt);

/// <summary>房间成员。</summary>
public sealed record RoomMemberInfo(
    Guid UserId,
    string Username,
    int Level,
    string AccountMode,
    DateTimeOffset JoinedAt,
    DateTimeOffset LastSeenAt,
    bool Online);

/// <summary>房间详情（房间 + 成员）。</summary>
public sealed record RoomDetail(RoomInfo Room, IReadOnlyList<RoomMemberInfo> Members);

/// <summary>服务端业务错误（携带 HTTP 状态码与后端 error 文案）。</summary>
public sealed class ServerException : Exception
{
    public ServerException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}

/// <summary>MChub 平台账号与社交 API 客户端。</summary>
public sealed class ServerClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private string _baseUrl = "http://127.0.0.1:5080";

    public ServerClient(HttpClient http)
    {
        _http = http;
    }

    public string BaseUrl
    {
        get => _baseUrl;
        set => _baseUrl = string.IsNullOrWhiteSpace(value) ? "http://127.0.0.1:5080" : value.TrimEnd('/');
    }

    public string? AccessToken { get; set; }

    public bool IsLoggedIn => !string.IsNullOrWhiteSpace(AccessToken);

    public async Task<ServerAuth> RegisterAsync(string email, string username, string password, string? inviteCode = null, CancellationToken cancellationToken = default)
        => await SendAsync<ServerAuth>(HttpMethod.Post, "/api/auth/register",
            new { email, username, password, inviteCode }, cancellationToken).ConfigureAwait(false);

    public async Task<ServerAuth> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
        => await SendAsync<ServerAuth>(HttpMethod.Post, "/api/auth/login",
            new { email, password }, cancellationToken).ConfigureAwait(false);

    public async Task<ServerAuth> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
        => await SendAsync<ServerAuth>(HttpMethod.Post, "/api/auth/refresh",
            new { refreshToken }, cancellationToken).ConfigureAwait(false);

    public async Task<ServerUser> MeAsync(CancellationToken cancellationToken = default)
        => await SendAsync<ServerUser>(HttpMethod.Get, "/api/me", null, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ServerFriend>> GetFriendsAsync(CancellationToken cancellationToken = default)
        => await SendAsync<List<ServerFriend>>(HttpMethod.Get, "/api/friends", null, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ServerFriendRequest>> GetFriendRequestsAsync(CancellationToken cancellationToken = default)
        => await SendAsync<List<ServerFriendRequest>>(HttpMethod.Get, "/api/friends/requests", null, cancellationToken).ConfigureAwait(false);

    public async Task<ServerFriendRequest> SendFriendRequestAsync(string username, CancellationToken cancellationToken = default)
        => await SendAsync<ServerFriendRequest>(HttpMethod.Post, "/api/friends/requests",
            new { username }, cancellationToken).ConfigureAwait(false);

    public async Task AcceptFriendRequestAsync(Guid requestId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Post, $"/api/friends/requests/{requestId}/accept", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task RemoveFriendAsync(Guid userId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Delete, $"/api/friends/{userId}", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ServerMessage>> GetMessagesAsync(Guid otherUserId, int limit = 50, CancellationToken cancellationToken = default)
        => await SendAsync<List<ServerMessage>>(HttpMethod.Get, $"/api/messages/{otherUserId}?limit={limit}", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<ServerMessage> SendMessageAsync(Guid otherUserId, string text, CancellationToken cancellationToken = default)
        => await SendAsync<ServerMessage>(HttpMethod.Post, $"/api/messages/{otherUserId}",
            new { text }, cancellationToken).ConfigureAwait(false);

    public async Task ReportAsync(Guid? targetUserId, string category, string description, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Post, "/api/reports",
            new { targetUserId, category, description }, cancellationToken).ConfigureAwait(false);

    // ---- 联机房间 ----

    public async Task<IReadOnlyList<RoomInfo>> GetRoomsAsync(string scope = "public", CancellationToken cancellationToken = default)
        => await SendAsync<List<RoomInfo>>(HttpMethod.Get, $"/api/rooms?scope={scope}", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<RoomDetail> CreateRoomAsync(
        string name,
        string mode,
        string? password,
        bool verifyOfficial,
        int maxPlayers,
        string? gameAddress,
        string accountMode,
        CancellationToken cancellationToken = default)
        => await SendAsync<RoomDetail>(HttpMethod.Post, "/api/rooms",
            new { name, mode, password, verifyOfficial, maxPlayers, gameAddress, accountMode }, cancellationToken)
            .ConfigureAwait(false);

    public async Task<RoomDetail> GetRoomAsync(Guid roomId, CancellationToken cancellationToken = default)
        => await SendAsync<RoomDetail>(HttpMethod.Get, $"/api/rooms/{roomId}", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<RoomDetail> JoinRoomAsync(
        Guid roomId,
        string? password,
        string accountMode,
        CancellationToken cancellationToken = default)
        => await SendAsync<RoomDetail>(HttpMethod.Post, $"/api/rooms/{roomId}/join",
            new { password, accountMode }, cancellationToken).ConfigureAwait(false);

    public async Task LeaveRoomAsync(Guid roomId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Post, $"/api/rooms/{roomId}/leave", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task CloseRoomAsync(Guid roomId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Post, $"/api/rooms/{roomId}/close", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task HeartbeatRoomAsync(Guid roomId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Post, $"/api/rooms/{roomId}/heartbeat", null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<RoomMemberInfo>> GetRoomMembersAsync(Guid roomId, CancellationToken cancellationToken = default)
        => await SendAsync<List<RoomMemberInfo>>(HttpMethod.Get, $"/api/rooms/{roomId}/members", null, cancellationToken)
            .ConfigureAwait(false);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, _baseUrl + path);
        if (!string.IsNullOrWhiteSpace(AccessToken))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ServerException(0, "无法连接服务器：" + ex.Message);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new ServerException(401, "登录已失效，请重新登录。");
            }

            var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new ServerException((int)response.StatusCode, ExtractError(payload, response.StatusCode));
            }

            if (string.IsNullOrWhiteSpace(payload))
            {
                throw new ServerException((int)response.StatusCode, "服务器返回了空响应。");
            }

            var value = JsonSerializer.Deserialize<T>(payload, JsonOptions);
            return value ?? throw new ServerException((int)response.StatusCode, "服务器响应格式无法解析。");
        }
    }

    private static string ExtractError(string payload, HttpStatusCode statusCode)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return "请求失败（HTTP " + (int)statusCode + "）。";
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in new[] { "error", "message", "detail", "title" })
                {
                    if (document.RootElement.TryGetProperty(key, out var value)
                        && value.ValueKind == JsonValueKind.String)
                    {
                        var text = value.GetString();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            return text;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // 非 JSON（例如网关错误页），退回原始文本。
        }

        return payload.Length > 300 ? payload[..300] : payload;
    }
}
