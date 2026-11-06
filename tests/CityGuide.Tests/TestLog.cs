using CityGuide.Web.Data;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CityGuide.Tests;

/// <summary>Builds an AdminLog for unit tests (no signed-in user, so entries are written as "system").</summary>
internal static class TestLog
{
    public static AdminLog Create(AppDbContext db) =>
        new(db, new HttpContextAccessor(), new CityClock(Options.Create(new SiteOptions())), NullLogger<AdminLog>.Instance);
}
