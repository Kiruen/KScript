using KScript.Bytecode;

if (args is ["--worker"])
{
    await Worker.Run();
    return;
}

var builder = WebApplication.CreateBuilder(args);
int port = int.TryParse(System.Environment.GetEnvironmentVariable("KSIDE_PORT"), out int selected) ? selected : 5186;
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(System.Net.IPAddress.Loopback, port);
    options.Limits.MaxRequestBodySize = 350_000;
});
builder.Services.AddSingleton<DebugSession>();
var app = builder.Build();

app.Use(async (context, next) =>
{
    if (context.Request.Host.Host is not ("127.0.0.1" or "localhost"))
    {
        context.Response.StatusCode = 400;
        return;
    }
    if (context.Request.Path.StartsWithSegments("/api") && context.Request.Headers["X-KsIDE"] != "local")
    {
        context.Response.StatusCode = 403;
        return;
    }
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; object-src 'none'; frame-ancestors 'none'";
    await next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/inspect", async (WorkspaceRequest request) =>
{
    if (!request.Valid) return Results.BadRequest();
    using var worker = new WorkerProcess();
    var result = await worker.Send(request with { Action = "inspect" });
    return Results.Ok(result.Inspection ?? new Inspection([], [], [], result.Problem));
});
app.MapPost("/api/run", async (WorkspaceRequest request) =>
{
    if (!request.Valid) return Results.BadRequest();
    using var worker = new WorkerProcess();
    return Results.Ok(await worker.Send(request with { Action = "run" }));
});
app.MapPost("/api/debug", async (WorkspaceRequest request, DebugSession session) =>
{
    if (!request.Valid) return Results.BadRequest();
    return Results.Ok(await session.Send(request));
});

app.Run();

internal sealed record WorkspaceRequest(string Source, string Input, string Engine, string Action, string Session, int[] Breakpoints)
{
    internal bool Valid => (Source?.Length ?? 0) <= 24_000 && (Input?.Length ?? 0) <= 16_000
        && (Breakpoints?.Length ?? 0) <= 2_000;
}

internal sealed record Inspection(SyntaxRow[] Tokens, SyntaxRow[] Syntax, BytecodeRow[] Bytecode, Diagnostic Problem);
internal sealed record Diagnostic(string Code, string Message, int Line = 0, int Column = 0)
{
    internal static Diagnostic From(Exception error) => error switch
    {
        KScript.ParseException parse => new("KS1001", parse.Message, parse.Line, parse.Column),
        KScript.KException runtime => new("KS2001", runtime.Detail, runtime.Location),
        CompileException compile => new("KS3001", compile.Message, compile.Line),
        _ => new("KS0001", error.Message)
    };
}

internal sealed record WorkerReply(string Output = "", string Result = null, VmSnapshot Snapshot = null,
    Diagnostic Problem = null, string Session = null, Inspection Inspection = null);
