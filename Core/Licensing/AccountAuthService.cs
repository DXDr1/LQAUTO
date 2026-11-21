using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace LQAUTO.Core.Licensing;

public sealed class AccountAuthService
{
    public const string ApiBaseUrl = "https://lqauto-auth.leduy22102000-a44.workers.dev";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri(ApiBaseUrl), Timeout = TimeSpan.FromSeconds(15) };
    private readonly AccountSessionStore _store = new();

    public string MachineHash => MachineFingerprint.GetMachineHash();

    public async Task<AuthResult> RegisterAsync(string username)
    {
        username = NormalizeUsername(username);
        if (!IsValidUsername(username)) return AuthResult.Fail("Username phải có 3-32 ký tự: a-z, 0-9 hoặc _.");
        using HttpResponseMessage response = await Http.PostAsJsonAsync("/api/register", new
        {
            username,
            machineHash = MachineHash
        });
        if (response.IsSuccessStatusCode) return AuthResult.Ok("Đăng ký thành công. Tài khoản đang chờ admin duyệt.", "pending");
        return AuthResult.Fail(await ReadErrorAsync(response));
    }

    public async Task<AuthResult> LoginAsync(string username)
    {
        username = NormalizeUsername(username);
        if (!IsValidUsername(username)) return AuthResult.Fail("Username không hợp lệ.");
        using HttpResponseMessage response = await Http.PostAsJsonAsync("/api/login", new
        {
            username,
            machineHash = MachineHash
        });
        LoginResponse? login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(login?.Token))
            return AuthResult.Fail(MapError(login?.Error));

        _store.Save(login.Token, username);
        return AuthResult.Ok("Đăng nhập thành công.", "approved");
    }

    public async Task<bool> ValidateStoredSessionAsync()
    {
        AccountSession? session = _store.Load();
        if (string.IsNullOrWhiteSpace(session?.Token)) return false;
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/license/status");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        try
        {
            using HttpResponseMessage response = await Http.SendAsync(request);
            if (response.IsSuccessStatusCode) return true;
        }
        catch { return false; }

        _store.Delete();
        return false;
    }

    public void Logout() => _store.Delete();

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try { return MapError((await response.Content.ReadFromJsonAsync<LoginResponse>())?.Error); }
        catch { return $"Server trả về lỗi {(int)response.StatusCode}."; }
    }

    private static string MapError(string? error) => error switch
    {
        "username_exists" => "Username đã tồn tại.",
        "invalid_credentials" => "Username không tồn tại.",
        "pending" => "Tài khoản đang chờ admin duyệt.",
        "blocked" => "Tài khoản đã bị khóa.",
        "machine_mismatch" => "Tài khoản đã được liên kết với máy khác.",
        _ => "Không thể xác thực tài khoản. Vui lòng thử lại."
    };

    private static string NormalizeUsername(string value) => (value ?? string.Empty).Trim().ToLowerInvariant();
    private static bool IsValidUsername(string value) => System.Text.RegularExpressions.Regex.IsMatch(value, "^[a-z0-9_]{3,32}$");

    private sealed class LoginResponse { public string? Token { get; set; } public string? Error { get; set; } }
}

public sealed record AuthResult(bool Success, string Message, string? Status)
{
    public static AuthResult Ok(string message, string status) => new(true, message, status);
    public static AuthResult Fail(string message) => new(false, message, null);
}
