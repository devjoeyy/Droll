namespace Droll.Server.Api;

public static class ApiError
{
    public static ErrorDto Create(int status, string code, string message) => new(new ErrorDetailDto(message, status >= 500 ? "server_error" : "invalid_request_error", code));

    public static Task Write(HttpResponse response, int status, string code, string message)
    {
        response.StatusCode = status;
        return response.WriteAsJsonAsync(Create(status, code, message), Json.Options);
    }
}
