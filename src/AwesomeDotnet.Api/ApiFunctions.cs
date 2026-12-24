using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace AwesomeDotnet.Api;

public sealed class ApiFunctions
{
    private readonly SubmissionService _submissions;
    private readonly CatalogLookup _catalog;

    public ApiFunctions(SubmissionService submissions, CatalogLookup catalog)
    {
        _submissions = submissions;
        _catalog = catalog;
    }

    [Function("GetCategories")]
    public IActionResult GetCategories(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "categories")] HttpRequest req) =>
        new OkObjectResult(_catalog.Categories.Select(category => new { category.Id, category.Name }));

    [Function("CreateSubmission")]
    public async Task<IActionResult> CreateSubmission(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "submissions")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.CreateAsync(req, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("ListMySubmissions")]
    public async Task<IActionResult> ListMine(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "submissions")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.ListMineAsync(req, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("GetMySubmission")]
    public async Task<IActionResult> GetMine(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "submissions/{id}")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.GetMineAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("RunSubmissionChecks")]
    public async Task<IActionResult> RunChecks(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "submissions/{id}/checks")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.RunChecksAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("RunSubmissionAiReview")]
    public async Task<IActionResult> RunAiReview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "submissions/{id}/ai-review")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.RunAiReviewAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("ListReviewSubmissions")]
    public async Task<IActionResult> ListReview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "review/submissions")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.ListForReviewAsync(req, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("GetReviewSubmission")]
    public async Task<IActionResult> GetReview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "review/submissions/{id}")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.GetForReviewAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("ApproveReviewSubmission")]
    public async Task<IActionResult> ApproveReview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "review/submissions/{id}/approve")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.ApproveAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("RejectReviewSubmission")]
    public async Task<IActionResult> RejectReview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "review/submissions/{id}/reject")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.RejectAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }

    [Function("AppealSubmission")]
    public async Task<IActionResult> Appeal(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "submissions/{id}/appeal")] HttpRequest req,
        string id,
        CancellationToken cancellationToken)
    {
        var (status, body) = await _submissions.AppealAsync(req, id, cancellationToken);
        return new ObjectResult(body) { StatusCode = status };
    }
}
