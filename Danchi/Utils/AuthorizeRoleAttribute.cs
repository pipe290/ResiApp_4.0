using System.Web;
using System.Web.Mvc;
using System.Web.Security;

namespace ResiApp.Utils
{
    public class AuthorizeRoleAttribute : AuthorizeAttribute
    {
        private readonly string _role;

        public AuthorizeRoleAttribute(string role)
        {
            _role = role;
        }

        protected override bool AuthorizeCore(HttpContextBase httpContext)
        {
            // 1. Verificar cookie de FormsAuthentication (no depende de Session)
            var cookie = httpContext.Request.Cookies[FormsAuthentication.FormsCookieName];
            if (cookie == null) return false;

            FormsAuthenticationTicket ticket;
            try { ticket = FormsAuthentication.Decrypt(cookie.Value); }
            catch { return false; }

            if (ticket == null || ticket.Expired) return false;

            // 2. Verificar el rol guardado en el ticket
            return ticket.UserData == _role;
        }

        protected override void HandleUnauthorizedRequest(AuthorizationContext filterContext)
        {
            // Si no está autenticado → Login
            // Si está autenticado pero sin permiso → Unauthorized
            var cookie = filterContext.HttpContext.Request.Cookies[FormsAuthentication.FormsCookieName];
            bool hasValidCookie = false;

            if (cookie != null)
            {
                try
                {
                    var ticket = FormsAuthentication.Decrypt(cookie.Value);
                    hasValidCookie = ticket != null && !ticket.Expired;
                }
                catch { }
            }

            if (!hasValidCookie)
            {
                FormsAuthentication.SignOut();
                filterContext.Result = new RedirectResult(
                    FormsAuthentication.LoginUrl + "?returnUrl=" +
                    HttpUtility.UrlEncode(filterContext.HttpContext.Request.Url?.PathAndQuery)
                );
            }
            else
            {
                filterContext.Result = new RedirectToRouteResult(
                    new System.Web.Routing.RouteValueDictionary(
                        new { controller = "Error", action = "Unauthorized" }
                    )
                );
            }
        }
    }
}