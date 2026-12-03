using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using LectureSearch.Blazor;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "/";
var apiBaseUri = new Uri(new Uri(builder.HostEnvironment.BaseAddress), apiBaseUrl);
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = apiBaseUri });
builder.Services.AddScoped<LectureSearch.Blazor.Services.LectureSearchApi>();

await builder.Build().RunAsync();
