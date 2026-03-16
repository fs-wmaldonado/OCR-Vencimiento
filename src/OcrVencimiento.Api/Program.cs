using OcrVencimiento.Api.Middleware;
using OcrVencimiento.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// ── Services ─────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "OCR Vencimiento API", Version = "v1" });
});

// CORS — read allowed origins from configuration; fallback to permissive for dev
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (allowedOrigins is { Length: > 0 })
        p.WithOrigins(allowedOrigins).AllowAnyMethod().AllowAnyHeader();
    else
        p.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
}));

// Clean Architecture DI — all engines + barcode + resolver:
builder.Services.AddOcrInfrastructure(builder.Configuration);

var app = builder.Build();

// ── Pipeline ─────────────────────────────────────────────────────
app.UseMiddleware<GlobalExceptionMiddleware>();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();

app.Run();
