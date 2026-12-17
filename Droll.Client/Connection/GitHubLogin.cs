using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Droll.Client.Connection;

public class LoginException(string message) : Exception(message);

public class GitHubLogin(ServerClient server, string clientId, string fingerprint)
{
    private const string AuthorizeEndpoint = "https://github.com/login/oauth/authorize";
    private const string Scope = "user:email";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public async Task<SignInResponse> RunAsync(Action<Uri> openBrowser, CancellationToken token)
    {
        if (clientId.Length == 0) throw new LoginException("GitHub sign in is not set up on the server yet. Press 5 there to do it.");

        var secret = SignInProof.NewSecret();
        var state = SignInProof.NewSecret();
        var challenge = SignInProof.CodeChallenge(SignInProof.CodeVerifier(secret, fingerprint));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var query = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirect,
            ["scope"] = Scope,
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["allow_signup"] = "false",
        };
        openBrowser(new Uri($"{AuthorizeEndpoint}?{string.Join('&', query.Select(q => $"{q.Key}={Uri.EscapeDataString(q.Value)}"))}"));

        var finished = new TaskCompletionSource<SignInResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var _ = token.Register(() => finished.TrySetCanceled(token));
        var used = 0;
        var accepting = AcceptAsync();
        try
        {
            return await finished.Task;
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
            await accepting;
        }

        async Task AcceptAsync()
        {
            var connections = new List<Task>();
            try
            {
                while (true) connections.Add(HandleAsync(await listener.AcceptTcpClientAsync(stop.Token)));
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                await Task.WhenAll(connections);
            }
        }

        async Task HandleAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    timeout.CancelAfter(RequestTimeout);
                    var stream = client.GetStream();
                    var answer = await ReadQueryAsync(stream, timeout.Token);
                    var isOurs = answer != null && answer.TryGetValue("state", out var actual) && actual == state;
                    if (!isOurs || Interlocked.Exchange(ref used, 1) == 1)
                    {
                        await WriteAsync(stream, 404, "Nothing here", "This page only waits for GitHub.");
                        return;
                    }
                    await CompleteAsync(stream, answer!);
                }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException)
                {
                }
            }
        }

        async Task CompleteAsync(NetworkStream stream, Dictionary<string, string> answer)
        {
            SignInResponse? session = null;
            Exception? problem = null;
            try
            {
                if (!answer.TryGetValue("code", out var code))
                    throw new LoginException(answer.GetValueOrDefault("error") == "access_denied" ? "The sign in was cancelled on GitHub." : $"GitHub refused: {answer.GetValueOrDefault("error_description") ?? answer.GetValueOrDefault("error") ?? "no reason given"}");
                session = await server.SignInAsync(new SignInRequest(code, secret, redirect, Environment.MachineName), token);
            }
            catch (Exception e)
            {
                problem = e;
            }
            try
            {
                if (session != null) await WriteAsync(stream, 200, "You are signed in", $"Welcome, {session.Email}. You can close this page and go back to the terminal.");
                else await WriteAsync(stream, 200, "That did not work", problem!.Message);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
            }
            if (session != null) finished.TrySetResult(session);
            else finished.TrySetException(problem!);
        }
    }

    private static async Task<Dictionary<string, string>?> ReadQueryAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[16 * 1024];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), token);
            if (read == 0) return null;
            length += read;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n")) break;
        }
        var line = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n")[0].Split(' ');
        if (line.Length != 3 || line[0] != "GET" || !line[1].StartsWith("/?")) return null;
        var query = new Dictionary<string, string>();
        foreach (var pair in line[1][2..].Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2) query[Uri.UnescapeDataString(parts[0])] = Uri.UnescapeDataString(parts[1].Replace('+', ' '));
        }
        return query;
    }

    private static async Task WriteAsync(NetworkStream stream, int status, string title, string text)
    {
        var flakes = string.Concat(Enumerable.Range(0, 40).Select(i =>
            $"<i style=\"left:{i * 37 % 100}%;animation-duration:{7 + i * 13 % 9}s;animation-delay:-{i * 7 % 16}s;opacity:{0.2 + i % 5 * 0.15:0.00}\">{(i % 3 == 0 ? "❄" : "•")}</i>"));
        var body = Encoding.UTF8.GetBytes($$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Droll</title>
            <style>
            body{margin:0;height:100vh;display:grid;place-items:center;background:#0f1320;color:#d8deee;font:17px/1.6 system-ui,sans-serif;overflow:hidden}
            main{text-align:center;max-width:32rem;padding:2rem}
            b{display:block;font:700 3.2rem/1 ui-monospace,monospace;letter-spacing:.12em;background:linear-gradient(90deg,#ff6a3d,#ffb454,#ffe29a);-webkit-background-clip:text;background-clip:text;color:transparent}
            h1{font-size:1.35rem;margin:1.6rem 0 .3rem} p{margin:0;color:#8b97b8}
            i{position:fixed;top:-2rem;font-style:normal;color:#c9d6f5;animation:fall linear infinite}
            @keyframes fall{to{transform:translate(3rem,110vh)} } @media(prefers-reduced-motion){i{display:none} }
            </style>
            {{(DateTime.Now.Month == 12 ? flakes : "")}}<main><b>DROLL</b><h1>{{WebUtility.HtmlEncode(title)}}</h1><p>{{WebUtility.HtmlEncode(text)}}</p></main>
            <script>history.replaceState(null,"","/")</script></html>
            """);
        var head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        using var timeout = new CancellationTokenSource(RequestTimeout);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
        await stream.WriteAsync(body, timeout.Token);
        await stream.FlushAsync(timeout.Token);
    }
}
