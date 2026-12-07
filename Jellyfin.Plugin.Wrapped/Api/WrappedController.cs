using System.Text.Json;
using Jellyfin.Plugin.Wrapped.Configuration;
using Jellyfin.Plugin.Wrapped.Data;
using Jellyfin.Plugin.Wrapped.Stats;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Wrapped.Api;

/// <summary>
/// GET /Wrapped        – the recap page (anyone can load it; data needs sign-in)
/// GET /Wrapped/Stats  – stats for the signed-in user (admins can pass userId)
/// POST /Wrapped/RemoveImported – admin: drop imported history
/// </summary>
[ApiController]
[Route("Wrapped")]
public class WrappedController : ControllerBase
{
    private const string UserIdClaim = "Jellyfin-UserId";
    private const string AdminRole = "Administrator";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly HistoryStore _store;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;

    public WrappedController(HistoryStore store, IUserManager userManager, ILibraryManager libraryManager)
    {
        _store = store;
        _userManager = userManager;
        _libraryManager = libraryManager;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Page()
    {
        using var stream = typeof(WrappedController).Assembly
            .GetManifestResourceStream("Jellyfin.Plugin.Wrapped.Web.wrapped.html");
        if (stream is null)
        {
            return NotFound();
        }

        using var reader = new StreamReader(stream);
        return Content(reader.ReadToEnd(), "text/html; charset=utf-8");
    }

    [HttpGet("banner.js")]
    [AllowAnonymous]
    public IActionResult BannerScript()
    {
        using var stream = typeof(WrappedController).Assembly
            .GetManifestResourceStream("Jellyfin.Plugin.Wrapped.Web.banner.js");
        if (stream is null)
        {
            return NotFound();
        }

        using var reader = new StreamReader(stream);
        Response.Headers["Cache-Control"] = "no-cache";
        return Content(reader.ReadToEnd(), "application/javascript; charset=utf-8");
    }

    /// <summary>Small payload for the home-page banner: whether to show it, and a teaser line.</summary>
    [HttpGet("Banner")]
    [Authorize]
    public IActionResult Banner()
    {
        var me = CurrentUserId();
        if (me == Guid.Empty)
        {
            return Unauthorized();
        }

        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var now = DateTime.Now;
        var start = Math.Clamp(config.BannerStartMonth, 1, 12);

        // From the start month to the end of the year: this year's Wrapped.
        // In January (unless the banner starts in January): last year's.
        int? year = now.Month >= start ? now.Year
            : now.Month == 1 ? now.Year - 1
            : null;

        if (!config.BannerEnabled || year is null)
        {
            var why = config.BannerEnabled ? $"banner starts in month {start}" : "banner turned off in settings";
            return Content(JsonSerializer.Serialize(new { show = false, reason = why }, JsonOptions), "application/json");
        }

        var user = _userManager.GetUserById(me);
        var stats = StatsCalculator.Build(
            _store.GetAll(),
            me,
            user?.Username ?? string.Empty,
            year.Value,
            config.CountImportedHistory,
            false,
            _ => string.Empty);

        var payload = new
        {
            show = stats.Plays > 0,
            reason = stats.Plays > 0 ? "ready" : $"no plays logged for {year.Value} yet",
            year = year.Value,
            hours = (int)Math.Round(stats.TotalMinutes / 60),
            topShow = stats.TopShows.FirstOrDefault()?.Name ?? stats.TopMovies.FirstOrDefault()?.Name,
            personality = stats.Personality
        };
        return Content(JsonSerializer.Serialize(payload, JsonOptions), "application/json");
    }

    [HttpGet("Stats")]
    [Authorize]
    public IActionResult Stats([FromQuery] int? year, [FromQuery] Guid? userId)
    {
        var me = CurrentUserId();
        if (me == Guid.Empty)
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole(AdminRole);
        var target = userId is { } requested && requested != Guid.Empty ? requested : me;
        if (target != me && !isAdmin)
        {
            return StatusCode(403);
        }

        var user = _userManager.GetUserById(target);
        if (user is null)
        {
            return NotFound();
        }

        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var stats = StatsCalculator.Build(
            _store.GetAll(),
            target,
            user.Username,
            year ?? DateTime.Now.Year,
            config.CountImportedHistory,
            isAdmin || config.ShowLeaderboardToEveryone,
            id => _userManager.GetUserById(id)?.Username ?? "Someone who left",
            CountEpisodes);

        if (isAdmin)
        {
            stats.Users = _userManager.GetUsers()
                .Select(u => new UserOption { Id = u.Id, Name = u.Username })
                .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return Content(JsonSerializer.Serialize(stats, JsonOptions), "application/json");
    }

    [HttpPost("RemoveImported")]
    [Authorize]
    public IActionResult RemoveImported()
    {
        if (!User.IsInRole(AdminRole))
        {
            return StatusCode(403);
        }

        var removed = _store.RemoveImported();
        return Content(JsonSerializer.Serialize(new { removed }, JsonOptions), "application/json");
    }

    private int? CountEpisodes(Guid seriesId)
    {
        if (_libraryManager.GetItemById(seriesId) is not Folder series)
        {
            return null;
        }

        return series.GetRecursiveChildren(i => i is Episode).Count;
    }

    private Guid CurrentUserId()
        => Guid.TryParse(User.FindFirst(UserIdClaim)?.Value, out var id) ? id : Guid.Empty;
}
