using EleosHope.Console;
using EleosHope.Console.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Same origin as the Api that served this console: every call goes
// to the real /consola endpoints with the session (or partitioned
// embed) cookie the browser already holds. No token in the client.
builder.Services.AddScoped(_ => new HttpClient
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
});
builder.Services.AddMudServices();
// One app-wide reactive state (Arlex, 2027-01-01): components read
// it, subscribe to its changes and re-render only themselves; each
// component also keeps its own local state (forms, panels, busy).
builder.Services.AddScoped<ConsoleApi>();
builder.Services.AddScoped<ConsoleState>();

await builder.Build().RunAsync();
