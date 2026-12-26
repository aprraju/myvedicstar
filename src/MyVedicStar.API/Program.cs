using MyVedicPlatform.Api.Hosting;
using MyVedicStar.API.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddMyVedicStarModule(builder.Configuration);
// Called here, not in MyVedicStar.Hosting: the OpenAPI source generator adds this host's XML doc comments only to an
// AddOpenApi call compiled in this assembly.
builder.Services.AddOpenApi();
builder.Services.AddApiInfrastructure<MyVedicPlatform.Api.Hosting.OpenApi.ApiDocumentTransformer>(builder.Configuration);
builder.Services.AddExceptionHandler<MyVedicStar.API.Authorization.ErrorHandling.GlobalExceptionHandler>();
builder.Services.AddApiResponseCompression(builder.Configuration);

var app = builder.Build();
app.UseGatewayOnly();
app.UseApiResponseCompression();
app.UseUnpublishedApiDocumentation();
app.UseApiInfrastructure();
app.Run();

public partial class Program;
