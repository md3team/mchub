using System.Net;
using System.Text;
using MChub.Core.Social;
using Xunit;

namespace MChub.Tests;

public class RoomClientTests
{
    [Fact]
    public async Task GetRoomsAsync_ParsesLobby()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """[{"id":"44444444-4444-4444-4444-444444444444","name":"Test Room","mode":"public","verifyOfficial":true,"maxPlayers":8,"gameAddress":"127.0.0.1:25565","ownerId":"11111111-1111-1111-1111-111111111111","ownerName":"owner","memberCount":2,"hasPassword":false,"createdAt":"2026-12-06T10:00:00+00:00"}]"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };

        var rooms = await client.GetRoomsAsync("public");

        var room = Assert.Single(rooms);
        Assert.Equal("Test Room", room.Name);
        Assert.True(room.VerifyOfficial);
        Assert.Equal(2, room.MemberCount);
        Assert.Equal("127.0.0.1:25565", room.GameAddress);
        Assert.EndsWith("/api/rooms?scope=public", handler.LastUri);
        Assert.Equal("token", handler.LastAuthorization);
    }

    [Fact]
    public async Task CreateRoomAsync_PostsModeAndParsesDetail()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Created,
            """{"room":{"id":"44444444-4444-4444-4444-444444444444","name":"Secret","mode":"password","verifyOfficial":false,"maxPlayers":8,"gameAddress":null,"ownerId":"11111111-1111-1111-1111-111111111111","ownerName":"owner","memberCount":1,"hasPassword":true,"createdAt":"2026-12-06T10:00:00+00:00"},"members":[{"userId":"11111111-1111-1111-1111-111111111111","username":"owner","level":1,"accountMode":"offline","joinedAt":"2026-12-06T10:00:00+00:00","lastSeenAt":"2026-12-06T10:00:00+00:00","online":true}]}"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };

        var detail = await client.CreateRoomAsync("Secret", "password", "abc123", false, 8, null, "offline");

        Assert.Equal("Secret", detail.Room.Name);
        Assert.True(detail.Room.HasPassword);
        var member = Assert.Single(detail.Members);
        Assert.Equal("owner", member.Username);
        Assert.EndsWith("/api/rooms", handler.LastUri);
        Assert.Contains("\"mode\":\"password\"", handler.LastBody);
        Assert.Contains("\"password\":\"abc123\"", handler.LastBody);
    }

    [Fact]
    public async Task JoinRoomAsync_Forbidden_ThrowsWithServerMessage()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Forbidden,
            """{"error":"该房间仅限房主的好友加入。"}"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };

        var ex = await Assert.ThrowsAsync<ServerException>(() => client.JoinRoomAsync(Guid.NewGuid(), null, "offline"));
        Assert.Equal(403, ex.StatusCode);
        Assert.Contains("仅限房主的好友", ex.Message);
    }

    [Fact]
    public async Task HeartbeatRoomAsync_UsesRoomHeartbeatPath()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"status":"ok"}"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };
        var roomId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        await client.HeartbeatRoomAsync(roomId);

        Assert.Equal("POST", handler.LastMethod);
        Assert.EndsWith("/api/rooms/44444444-4444-4444-4444-444444444444/heartbeat", handler.LastUri);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public string LastMethod { get; private set; } = string.Empty;
        public string LastUri { get; private set; } = string.Empty;
        public string LastBody { get; private set; } = string.Empty;
        public string? LastAuthorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastMethod = request.Method.Method;
            LastUri = request.RequestUri!.ToString();
            LastAuthorization = request.Headers.Authorization?.Parameter;
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return _responder(request);
        }
    }
}
