using System.Text;

namespace CityGuide.Web.Api;

/// <summary>
/// Turns away a request that carries a NUL character in its address, its query string or its JSON body (as the \u0000 escape).
/// No honest visitor sends one, and PostgreSQL refuses a NUL in text, so it would only cause a server error. The body is read
/// (already limited in size by the server) and put back for the endpoint. Form fields are cleaned where they are read
/// (<c>FormsApi.Text</c>), and every other text on its way to the database goes through <c>TextClean</c>.
/// </summary>
public class NulGuard(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        var request = ctx.Request;
        if ((request.Path.HasValue && request.Path.Value!.Contains('\0')) ||
            (request.QueryString.HasValue && request.QueryString.Value!.Contains("%00", StringComparison.OrdinalIgnoreCase)))
        {
            await Refuse(ctx);
            return;
        }

        if (request.ContentType is { } type && type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) &&
            (HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) || HttpMethods.IsPatch(request.Method)))
        {
            request.EnableBuffering();
            string body;
            try
            {
                using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                body = await reader.ReadToEndAsync();
            }
            catch (BadHttpRequestException e)
            {
                ctx.Response.StatusCode = e.StatusCode; // for example 413: the body is bigger than the server allows
                return;
            }
            request.Body.Position = 0;
            if (body.Contains('\0') || body.Contains("\\u0000", StringComparison.OrdinalIgnoreCase))
            {
                await Refuse(ctx);
                return;
            }
        }
        await next(ctx);
    }

    private static Task Refuse(HttpContext ctx)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return ctx.Response.WriteAsJsonAsync(new { status = 400, title = "Bad request" });
    }
}
