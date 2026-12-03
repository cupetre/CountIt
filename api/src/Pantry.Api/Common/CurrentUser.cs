using System.Security.Claims;

namespace Pantry.Api.Common;

/// <summary>The signed-in user. Only valid on endpoints that require authorization.</summary>
public class CurrentUser(IHttpContextAccessor http)
{
    public Guid Id => Guid.Parse(http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
