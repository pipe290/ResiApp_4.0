using System;
using System.Web.Mvc;

namespace ResiApp.Utils
{
    // Fires BEFORE the result executes so headers are set before any content is sent.
    // Skips file downloads — no-store/no-cache breaks PDF/Excel downloads in some browsers.
    public class NoCacheAttribute : ActionFilterAttribute
    {
        public override void OnResultExecuting(ResultExecutingContext filterContext)
        {
            if (filterContext.Result is FileResult)
            {
                base.OnResultExecuting(filterContext);
                return;
            }

            var response = filterContext.HttpContext.Response;
            response.Cache.SetCacheability(System.Web.HttpCacheability.NoCache);
            response.Cache.SetNoStore();
            response.Cache.AppendCacheExtension("must-revalidate");
            response.Cache.SetExpires(DateTime.UtcNow.AddSeconds(-1));
            base.OnResultExecuting(filterContext);
        }
    }
}
