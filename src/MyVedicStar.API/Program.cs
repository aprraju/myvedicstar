using GeoNames;
using GeoNames.Business;
using MyVedicDay.Api.Infrastructure;
using MyVedicStar.API.Hosting;
using MyVedicDay.Caching;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddMyVedicStarModule(builder.Configuration);
builder.Services.AddApiInfrastructure(builder.Configuration);
builder.Services.AddGeoNamesLocationSearch(builder.Configuration);
builder.Services.AddLocationLookupBusiness();
builder.Services.AddDistributedObjectCache(builder.Configuration);
builder.Services.AddExceptionHandler<MyVedicStar.API.Authorization.ErrorHandling.GlobalExceptionHandler>();

var app = builder.Build();
app.UseApiInfrastructure();
app.Run();

public partial class Program;
