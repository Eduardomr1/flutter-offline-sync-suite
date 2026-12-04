using System.Text.Json;
using FieldSync.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Api.Middleware;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ProblemDetails problem = exception switch
        {
            ValidationException validationEx => CreateValidationProblem(httpContext, validationEx),
            DomainValidationException domainEx => CreateDomainValidationProblem(httpContext, domainEx),
            WorkOrderNotFoundException notFoundEx => new ProblemDetails
            {
                Type = "https://httpstatuses.com/404",
                Title = "Resource Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = notFoundEx.Message,
                Instance = httpContext.Request.Path
            },
            AttachmentNotFoundException attachmentNotFoundEx => new ProblemDetails
            {
                Type = "https://httpstatuses.com/404",
                Title = "Resource Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = attachmentNotFoundEx.Message,
                Instance = httpContext.Request.Path
            },
            SyncConflictNotFoundException conflictNotFoundEx => new ProblemDetails
            {
                Type = "https://httpstatuses.com/404",
                Title = "Resource Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = conflictNotFoundEx.Message,
                Instance = httpContext.Request.Path
            },
            SyncConflictAlreadyResolvedException alreadyResolvedEx => CreateAlreadyResolvedProblem(httpContext, alreadyResolvedEx),
            ConcurrencyConflictException conflictEx => CreateConcurrencyProblem(httpContext, conflictEx),
            DbUpdateConcurrencyException => new ProblemDetails
            {
                Type = "https://httpstatuses.com/409",
                Title = "Optimistic Concurrency Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = "The record was modified concurrently by another device or technician. Pull the latest version and retry.",
                Instance = httpContext.Request.Path
            },
            _ => new ProblemDetails
            {
                Type = "https://httpstatuses.com/500",
                Title = "Internal Server Error",
                Status = StatusCodes.Status500InternalServerError,
                Detail = "An unexpected error occurred while processing the request.",
                Instance = httpContext.Request.Path
            }
        };

        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        if ((problem.Status ?? 500) >= 500)
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            _logger.LogWarning(exception, "Handled domain/validation exception ({Status}) on {Method} {Path}", problem.Status, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(
            problem,
            problem.GetType(),
            (JsonSerializerOptions?)null,
            "application/problem+json",
            cancellationToken);

        return true;
    }

    private static ValidationProblemDetails CreateValidationProblem(HttpContext httpContext, ValidationException ex)
    {
        var errors = ex.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => string.IsNullOrWhiteSpace(g.Key) ? "request" : g.Key,
                g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        return new ValidationProblemDetails(errors)
        {
            Type = "https://httpstatuses.com/400",
            Title = "Validation Failed",
            Status = StatusCodes.Status400BadRequest,
            Detail = "One or more request validation errors occurred.",
            Instance = httpContext.Request.Path
        };
    }

    private static ValidationProblemDetails CreateDomainValidationProblem(HttpContext httpContext, DomainValidationException ex)
    {
        var errors = ex.Errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        return new ValidationProblemDetails(errors)
        {
            Type = "https://httpstatuses.com/400",
            Title = "Domain Validation Failed",
            Status = StatusCodes.Status400BadRequest,
            Detail = ex.Message,
            Instance = httpContext.Request.Path
        };
    }

    private static ProblemDetails CreateConcurrencyProblem(HttpContext httpContext, ConcurrencyConflictException ex)
    {
        var problem = new ProblemDetails
        {
            Type = "https://httpstatuses.com/409",
            Title = "Version Conflict",
            Status = StatusCodes.Status409Conflict,
            Detail = ex.Message,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["workOrderId"] = ex.WorkOrderId;
        problem.Extensions["expectedVersion"] = ex.ExpectedVersion;
        problem.Extensions["currentVersion"] = ex.CurrentVersion;
        return problem;
    }

    private static ProblemDetails CreateAlreadyResolvedProblem(
        HttpContext httpContext,
        SyncConflictAlreadyResolvedException ex)
    {
        var problem = new ProblemDetails
        {
            Type = "https://httpstatuses.com/409",
            Title = "Conflict Already Resolved",
            Status = StatusCodes.Status409Conflict,
            Detail = ex.Message,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["conflictId"] = ex.ConflictId;
        problem.Extensions["currentStatus"] = ex.CurrentStatus.ToString();
        return problem;
    }
}
