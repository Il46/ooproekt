var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "Nciskve.Demo.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.IdleTimeout = TimeSpan.FromHours(8);
});
builder.Services.AddSingleton<Nciskve.Services.WorkspaceService>();
builder.Services.AddSingleton<Nciskve.Services.ChatAttachmentService>();
builder.Services.Configure<Nciskve.Models.EcpOptions>(
    builder.Configuration.GetSection("Ecp"));
builder.Services.Configure<Nciskve.Models.DemoOptions>(
    builder.Configuration.GetSection("Demo"));
builder.Services.AddSingleton<Nciskve.Services.EcpAuthenticationService>();

var app = builder.Build();
var workspace = app.Services.GetRequiredService<Nciskve.Services.WorkspaceService>();
Console.WriteLine($"Хранилище данных: JSON-файл {workspace.DataFilePath}. SQLite и PostgreSQL не используются.");

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Projects}/{action=Index}/{id?}");

app.Run();
