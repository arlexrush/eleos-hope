var builder = WebApplication.CreateBuilder(args);
// TODO: register Application, Infrastructure, Wolverine and MCP server.
var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "EleosHope" }));
app.Run();
