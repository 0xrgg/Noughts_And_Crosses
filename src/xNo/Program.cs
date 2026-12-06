using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.FluentUI.AspNetCore.Components;
using xNo.Components;
using xNo.Core.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddFluentUIComponents();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GameSession>();
builder.Services.AddSingleton<ICpuMoveProvider, CpuMoveProvider>();

builder.Services.AddSingleton<Client>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var apiKey = cfg.GetConnectionString("GeminiApi");

    return new Client(
        apiKey: apiKey,
        httpOptions: new HttpOptions
        {
            RetryOptions = new HttpRetryOptions
            {
                Attempts = 5,
                InitialDelay = 1,
                MaxDelay = 30,
                ExpBase = 2,
                Jitter = 1
            }
        }
    );
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
