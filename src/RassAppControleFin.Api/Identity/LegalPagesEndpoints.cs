namespace RassAppControleFin.Api.Identity;

public static class LegalPagesEndpoints
{
    public static void MapLegalPages(this WebApplication app)
    {
        Map("/privacy", "RassAppControleFin.PrivacyPolicy.html");
        Map("/account-deletion", "RassAppControleFin.AccountDeletion.html");
        void Map(string path, string resource) => app.MapGet(path, (HttpContext context) =>
        {
            context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            using var stream = typeof(LegalPagesEndpoints).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("Legal document resource missing.");
            using var reader = new StreamReader(stream);
            return Results.Content(reader.ReadToEnd(), "text/html; charset=utf-8");
        }).AllowAnonymous().RequireRateLimiting("public-api");
    }
}