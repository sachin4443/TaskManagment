using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Infrastructure;

/// <summary>Requires the authenticated user to hold the given module right (Root Admin always passes).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class RequirePermissionAttribute : TypeFilterAttribute
{
    public RequirePermissionAttribute(string module, PermissionAction action) : base(typeof(PermissionFilter))
    {
        Arguments = new object[] { module, action };
    }

    private class PermissionFilter : IAsyncAuthorizationFilter
    {
        private readonly string _module;
        private readonly PermissionAction _action;
        private readonly CurrentUser _current;

        public PermissionFilter(string module, PermissionAction action, CurrentUser current)
        {
            _module = module;
            _action = action;
            _current = current;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            {
                context.Result = new UnauthorizedResult();
                return;
            }
            if (!await _current.HasAsync(_module, _action))
            {
                context.Result = new ObjectResult(new { message = $"You need '{_action}' permission on '{_module}'." })
                { StatusCode = StatusCodes.Status403Forbidden };
            }
        }
    }
}

/// <summary>Only the Root Admin may call the endpoint.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class RootAdminOnlyAttribute : TypeFilterAttribute
{
    public RootAdminOnlyAttribute() : base(typeof(RootFilter)) { }

    private class RootFilter : IAsyncAuthorizationFilter
    {
        private readonly CurrentUser _current;
        public RootFilter(CurrentUser current) => _current = current;

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var user = await _current.GetAsync();
            if (user is null) { context.Result = new UnauthorizedResult(); return; }
            if (!user.IsRootAdmin)
                context.Result = new ObjectResult(new { message = "Only the Root Admin can perform this action." })
                { StatusCode = StatusCodes.Status403Forbidden };
        }
    }
}
