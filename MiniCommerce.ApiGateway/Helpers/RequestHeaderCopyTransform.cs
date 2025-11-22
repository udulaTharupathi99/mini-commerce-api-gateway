using Yarp.ReverseProxy.Transforms;

namespace MiniCommerce.ApiGateway.Helpers
{
    public class RequestHeaderCopyTransform : RequestTransform
    {
        private readonly string _headerName;

        public RequestHeaderCopyTransform(string headerName)
        {
            _headerName = headerName;
        }

        public override ValueTask ApplyAsync(RequestTransformContext context)
        {
            if (context.HttpContext.Request.Headers.TryGetValue(_headerName, out var values))
            {
                // Remove existing header first (if any)
                if (context.ProxyRequest.Headers.Contains(_headerName))
                    context.ProxyRequest.Headers.Remove(_headerName);

                // Add the values
                context.ProxyRequest.Headers.Add(_headerName, (IEnumerable<string>)values);
            }

            return ValueTask.CompletedTask;
        }
    }
}
