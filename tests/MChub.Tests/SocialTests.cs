using System.Net;
using System.Text;
using System.Text.Json;
using MChub.Core.Social;
using Xunit;

namespace MChub.Tests;

public class SocialTests
{
    [Fact]
    public async Task RegisterAsync_ParsesAuthResponse()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Created,
            """{"accessToken":"access-1","refreshToken":"refresh-1","user":{"id":"11111111-1111-1111-1111-111111111111","email":"a@b.com","username":"tester","level":1,"experience":0}}"""));

        var client = new ServerClient(new HttpClient(handler) { BaseAddress = null });
        client.BaseUrl = "http://127.0.0.1:5080";

        var auth = await client.RegisterAsync("a@b.com", "tester", "Passw0rd!");

        Assert.Equal("access-1", auth.AccessToken);
        Assert.Equal("tester", auth.User.Username);
        Assert.Equal("POST", handler.LastMethod);
        Assert.Equal("http://127.0.0.1:5080/api/auth/register", handler.LastUri);
        var body = handler.LastBody;
        Assert.Contains("\"email\":\"a@b.com\"", body);
        Assert.Contains("\"username\":\"tester\"", body);
    }

    [Fact]
    public async Task LoginAsync_ConflictStatus_ThrowsWithServerMessage()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Conflict, """{"error":"该邮箱已注册。"}"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080" };

        var ex = await Assert.ThrowsAsync<ServerException>(() => client.LoginAsync("a@b.com", "x"));
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("该邮箱已注册。", ex.Message);
    }

    [Fact]
    public async Task Unauthorized_Throws401Message()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "bad" };

        var ex = await Assert.ThrowsAsync<ServerException>(() => client.MeAsync());
        Assert.Equal(401, ex.StatusCode);
        Assert.Contains("登录已失效", ex.Message);
    }

    [Fact]
    public async Task GetFriendsAsync_ParsesList()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """[{"id":"22222222-2222-2222-2222-222222222222","username":"friend","level":3,"online":true}]"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };

        var friends = await client.GetFriendsAsync();

        var friend = Assert.Single(friends);
        Assert.Equal("friend", friend.Username);
        Assert.Equal(3, friend.Level);
        Assert.True(friend.Online);
        Assert.Equal("token", handler.LastAuthorization);
    }

    [Fact]
    public async Task SendMessageAsync_PostsTextAndParsesMessage()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Created,
            """{"id":"33333333-3333-3333-3333-333333333333","fromUserId":"11111111-1111-1111-1111-111111111111","text":"hello","sentAt":"2026-12-06T10:00:00+00:00","read":false}"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };
        var friendId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var message = await client.SendMessageAsync(friendId, "hello");

        Assert.Equal("hello", message.Text);
        Assert.False(message.Read);
        Assert.Equal("http://127.0.0.1:5080/api/messages/" + friendId, handler.LastUri);
        Assert.Contains("\"text\":\"hello\"", handler.LastBody);
    }

    [Fact]
    public async Task GetMessagesAsync_ParsesArray()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            """[{"id":"33333333-3333-3333-3333-333333333333","fromUserId":"11111111-1111-1111-1111-111111111111","text":"hi","sentAt":"2026-12-06T10:00:00+00:00","read":true}]"""));
        var client = new ServerClient(new HttpClient(handler)) { BaseUrl = "http://127.0.0.1:5080", AccessToken = "token" };

        var messages = await client.GetMessagesAsync(Guid.NewGuid(), 10);

        var message = Assert.Single(messages);
        Assert.Equal("hi", message.Text);
        Assert.True(message.Read);
        Assert.Contains("/api/messages/", handler.LastUri);
        Assert.Contains("limit=10", handler.LastUri);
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
