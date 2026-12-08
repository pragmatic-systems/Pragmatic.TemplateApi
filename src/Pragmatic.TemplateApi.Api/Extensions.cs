using System;
using System.Security.Claims;

namespace Pragmatic.TemplateApi.Api;

public static class Extensions
{
    public static string GetUserId(this ClaimsPrincipal user)
        => user.FindFirst("sub")?.Value
            ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? throw new UnauthorizedAccessException("The authenticated token is missing a 'sub' claim.");
}
