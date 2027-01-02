using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using Payslip.App;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton<Store>();

var host = builder.Build();
// The start is seconds of work on a slow phone. Each pause lets the page answer a tap on the first clock, see app.js.
await host.Services.GetRequiredService<IJSRuntime>().InvokeVoidAsync("app.pause");
await host.RunAsync();
