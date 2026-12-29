using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace QueueApi.Infrastructure;

public class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        switch (context.Exception)
        {
            case ConflictException conflict:
                context.Result =
                    new ConflictObjectResult(conflict.Message);

                context.ExceptionHandled = true;
                break;

            case HttpRequestException:
            case TaskCanceledException
                when !context.HttpContext.RequestAborted.IsCancellationRequested:

                context.Result = new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = "Dependent service unavailable",
                    Detail = "A required service could not complete the request."
                })
                {
                    StatusCode = StatusCodes.Status503ServiceUnavailable
                };

                context.ExceptionHandled = true;
                break;
        }
    }
}