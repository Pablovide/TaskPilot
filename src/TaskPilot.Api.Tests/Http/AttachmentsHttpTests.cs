using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Api.Tests.Http;

public sealed class AttachmentsHttpTests : IDisposable
{
    private readonly UploadHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static byte[] Bytes(int count, byte value = 7) => Enumerable.Repeat(value, count).ToArray();

    private static string ProblemCode(IActionResult result) => Assert.IsAssignableFrom<ApiProblem>(Assert.IsType<ProblemObjectResult>(result).Value).Code;

    // ---- upload: binding ----

    [Fact]
    public async Task AValidMultipartBodyIs201WithLocationAndTheDto()
    {
        _h.SetMultipart(("note", null, "ignored"u8.ToArray()), ("file", "résumé 2026.pdf", Bytes(100)));

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        var created = Assert.IsType<CreatedResult>(result);
        var dto = Assert.IsType<AttachmentDto>(created.Value);
        Assert.Equal(201, created.StatusCode);
        Assert.Equal($"/api/v1/tasks/{_h.Task.Id.Value}/attachments/{dto.Id}/content", created.Location);
        Assert.Equal("résumé 2026.pdf", dto.FileName);
        Assert.Equal("text/plain", dto.ContentType);
        Assert.Equal(100, dto.SizeBytes);
        Assert.Equal("Uploader", dto.UploaderDisplayName);
        Assert.Equal(1, _h.StoredFileCount());
    }

    [Fact]
    public async Task AMissingFilePartIs400AttachmentInvalid()
    {
        _h.SetMultipart(("other", "x.txt", Bytes(5)));

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        var problem = Assert.IsType<ProblemObjectResult>(result);
        Assert.Equal(400, problem.StatusCode);
        Assert.Equal("Tasks.AttachmentInvalid", Assert.IsAssignableFrom<ApiProblem>(problem.Value).Code);
        Assert.Contains("file", Assert.IsType<ValidationApiProblem>(problem.Value).Errors.Keys);
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Fact]
    public async Task APartWithoutAFileNameIsNotTheFile()
    {
        _h.SetMultipart(("file", null, Bytes(5)));

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        Assert.Equal("Tasks.AttachmentInvalid", ProblemCode(result));
    }

    [Fact]
    public async Task AnEmptyFileIs400AndNothingStaysOnDisk()
    {
        _h.SetMultipart(("file", "empty.txt", []));

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        Assert.Equal("Tasks.AttachmentInvalid", ProblemCode(result));
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("application/json")]
    [InlineData("multipart/form-data")]
    public async Task ABodyThatIsNotUsableMultipartIs400(string? contentType)
    {
        _h.Http.Request.ContentType = contentType;
        _h.Http.Request.Body = new MemoryStream("{}"u8.ToArray());

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        Assert.Equal("Tasks.AttachmentInvalid", ProblemCode(result));
    }

    [Fact]
    public async Task ATruncatedMultipartBodyIs400NotA500()
    {
        _h.Http.Request.ContentType = "multipart/form-data; boundary=XBOUNDARYX";
        _h.Http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("--XBOUNDARYX\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.txt\"\r\n\r\nabc"));

        var result = await _h.Controller.UploadAttachment(_h.Task.Id.Value);

        Assert.Equal(400, Assert.IsType<ProblemObjectResult>(result).StatusCode);
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Fact]
    public async Task AnUnknownTaskIs404()
    {
        _h.SetMultipart(("file", "a.txt", Bytes(5)));

        var result = await _h.Controller.UploadAttachment(Guid.NewGuid());

        Assert.Equal(404, Assert.IsType<ProblemObjectResult>(result).StatusCode);
        Assert.Equal(0, _h.StoredFileCount());
    }

    // ---- upload: every oversize path answers the same 413 problem ----

    private static void AssertTooLarge(IActionResult result)
    {
        var problem = Assert.IsType<ProblemObjectResult>(result);
        Assert.Equal(413, problem.StatusCode);
        var body = Assert.IsAssignableFrom<ApiProblem>(problem.Value);
        Assert.Equal(413, body.Status);
        Assert.Equal("Tasks.AttachmentTooLarge", body.Code);
        Assert.Contains(ProblemContentType.Value, problem.ContentTypes);
    }

    [Fact]
    public async Task AFileOverTheLimitIs413AndLeavesNoFile()
    {
        _h.SetMultipart(("file", "big.bin", Bytes((int)UploadHarness.Max + 1)));

        AssertTooLarge(await _h.Controller.UploadAttachment(_h.Task.Id.Value));
        Assert.Equal(0, _h.StoredFileCount());
        Assert.Empty(_h.Task.Attachments);
    }

    [Fact]
    public async Task AFileOfExactlyTheLimitIsAccepted()
    {
        _h.SetMultipart(("file", "max.bin", Bytes((int)UploadHarness.Max)));

        Assert.IsType<CreatedResult>(await _h.Controller.UploadAttachment(_h.Task.Id.Value));
    }

    [Fact]
    public async Task AChunkedBodyWithNoDeclaredLengthStillStopsAtTheLimit()
    {
        _h.SetMultipart(("file", "big.bin", Bytes((int)UploadHarness.Max * 5)));
        _h.Http.Request.ContentLength = null;

        AssertTooLarge(await _h.Controller.UploadAttachment(_h.Task.Id.Value));
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Fact]
    public async Task KestrelsRequestBodyTooLargeIsTheSame413()
    {
        _h.Http.Request.ContentType = "multipart/form-data; boundary=XBOUNDARYX";
        _h.Http.Request.Body = new TooLargeStream();

        AssertTooLarge(await _h.Controller.UploadAttachment(_h.Task.Id.Value));
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Fact]
    public void ADeclaredLengthOverTheRequestLimitIsRefusedBeforeAnyRead()
    {
        var http = UploadHarness.NewHttp();
        http.Request.ContentLength = UploadHarness.Max + UploadSizeLimitAttribute.MultipartOverheadBytes + 1;
        var context = new ResourceExecutingContext(
            new Microsoft.AspNetCore.Mvc.ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            [], []);

        new UploadSizeLimitAttribute().OnResourceExecuting(context);

        AssertTooLarge(context.Result!);
    }

    [Fact]
    public void ADeclaredLengthWithinTheRequestLimitPasses()
    {
        var http = UploadHarness.NewHttp();
        http.Request.ContentLength = UploadHarness.Max + UploadSizeLimitAttribute.MultipartOverheadBytes;
        var context = new ResourceExecutingContext(
            new Microsoft.AspNetCore.Mvc.ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            [], []);

        new UploadSizeLimitAttribute().OnResourceExecuting(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public void TheFormValueProvidersAreRemovedSoModelBindingLeavesTheBodyUnread()
    {
        // Regression (task 3.4 phase 5): the form value providers read the whole multipart body during model binding, so the
        // streamed MultipartReader found no `file` part and every real upload answered 400.
        var http = UploadHarness.NewHttp();
        var factories = new List<Microsoft.AspNetCore.Mvc.ModelBinding.IValueProviderFactory>
        {
            new Microsoft.AspNetCore.Mvc.ModelBinding.FormValueProviderFactory(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.FormFileValueProviderFactory(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.JQueryFormValueProviderFactory(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.RouteValueProviderFactory(),
        };
        var context = new ResourceExecutingContext(
            new Microsoft.AspNetCore.Mvc.ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            [], factories);

        new UploadSizeLimitAttribute().OnResourceExecuting(context);

        var remaining = Assert.Single(context.ValueProviderFactories);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ModelBinding.RouteValueProviderFactory>(remaining);
    }

    [Fact]
    public void TheDomainErrorMapsTo413()
    {
        Assert.Equal(413, TaskPilot.Domain.Tasks.TaskErrors.AttachmentTooLarge.ToStatusCode());
        Assert.Equal(400, TaskPilot.Domain.Tasks.TaskErrors.AttachmentInvalid.ToStatusCode());
    }

    // ---- download ----

    private async Task<Guid> UploadAsync(string fileName, string content = "hello")
    {
        _h.SetMultipart(("file", fileName, Encoding.UTF8.GetBytes(content)));
        var created = Assert.IsType<CreatedResult>(await _h.Controller.UploadAttachment(_h.Task.Id.Value));
        return Assert.IsType<AttachmentDto>(created.Value).Id;
    }

    [Fact]
    public async Task RemoveAttachmentReturns204AndAttachmentGone()
    {
        var id = await UploadAsync("remove.txt");
        _h.Http.Request.Headers[IfMatchHeader.Name] = IfMatchHeader.Format(1);
        var response = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, id, IfMatchHeader.Format(1));
        Assert.IsType<NoContentResult>(response);
        Assert.Empty(_h.Task.Attachments);
        Assert.Equal(0, _h.StoredFileCount());
    }

    [Fact]
    public async Task RemoveAttachmentFileDeleteFailsStillSucceedsLogsWarning()
    {
        var id = await UploadAsync("remove-fails.txt");
        _h.ControllerStorage.FailDeletes = true;
        var result = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, id, IfMatchHeader.Format(1));
        Assert.IsType<NoContentResult>(result);
        Assert.Contains(_h.ControllerLogger.Messages, message => message.Contains("AttachmentFileDeleteFailed", StringComparison.Ordinal));
        Assert.Equal(1, _h.StoredFileCount());
    }

    [Fact]
    public async Task RemoveAttachmentWithoutIfMatchReturns428()
    {
        var id = await UploadAsync("remove.txt");
        var result = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, id, null);
        Assert.Equal(428, Assert.IsType<ProblemObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task RemoveAttachmentStaleIfMatchReturns412()
    {
        var id = await UploadAsync("remove.txt");
        _h.Version = 2;
        _h.Http.Request.Headers[IfMatchHeader.Name] = IfMatchHeader.Format(1);
        var result = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, id, IfMatchHeader.Format(1));
        Assert.Equal(412, Assert.IsType<ProblemObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task RemoveAttachmentUnknownReturns404AttachmentNotFound()
    {
        _h.Http.Request.Headers[IfMatchHeader.Name] = IfMatchHeader.Format(1);
        var result = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, Guid.NewGuid(), IfMatchHeader.Format(1));
        Assert.Equal("Tasks.AttachmentNotFound", ProblemCode(result));
    }

    [Fact]
    public async Task RemoveAttachmentNoProjectAccessReturns404()
    {
        var id = await UploadAsync("remove.txt");
        _h.AccessAllowed = false;
        _h.Http.Request.Headers[IfMatchHeader.Name] = IfMatchHeader.Format(1);
        var result = await _h.Controller.RemoveAttachment(_h.Task.Id.Value, id, IfMatchHeader.Format(1));
        Assert.Equal(404, Assert.IsType<ProblemObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task DownloadIsAnAttachmentWithNosniffAndLength()
    {
        var id = await UploadAsync("report.txt");
        var http = UploadHarness.NewHttp();
        _h.Controller.ControllerContext.HttpContext = http;

        var result = await _h.Controller.DownloadAttachment(_h.Task.Id.Value, id);

        var file = Assert.IsType<FileStreamResult>(result);
        await using var stream = file.FileStream;
        Assert.Equal("text/plain", file.ContentType);
        Assert.Equal("nosniff", http.Response.Headers.XContentTypeOptions.ToString());
        Assert.Equal(5, http.Response.ContentLength);
        Assert.Equal("attachment; filename=\"report.txt\"; filename*=UTF-8''report.txt", http.Response.Headers.ContentDisposition.ToString());
        Assert.False(http.Response.Headers.ContainsKey("Accept-Ranges"));
        Assert.False(file.EnableRangeProcessing);
    }

    [Fact]
    public async Task DownloadOfAnUnknownAttachmentIs404AttachmentNotFound()
    {
        var result = await _h.Controller.DownloadAttachment(_h.Task.Id.Value, Guid.NewGuid());

        Assert.Equal(404, Assert.IsType<ProblemObjectResult>(result).StatusCode);
        Assert.Equal("Tasks.AttachmentNotFound", ProblemCode(result));
    }

    [Fact]
    public async Task DownloadWhoseFileIsGoneIs404ContentMissing()
    {
        var id = await UploadAsync("report.txt");
        var attachment = _h.Task.Attachments.Single(a => a.Id == AttachmentId.From(id));
        await _h.Storage.DeleteAsync(attachment.StorageKey);

        var result = await _h.Controller.DownloadAttachment(_h.Task.Id.Value, id);

        Assert.Equal("Tasks.AttachmentContentMissing", ProblemCode(result));
        Assert.Equal(404, Assert.IsType<ProblemObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task DownloadOfAnUnknownTaskIs404TaskNotFound()
    {
        var result = await _h.Controller.DownloadAttachment(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal("Tasks.NotFound", ProblemCode(result));
    }

    [Fact]
    public async Task ListReturnsTheUploadedFiles()
    {
        await UploadAsync("one.txt");
        await UploadAsync("two.txt");

        var result = await _h.Controller.ListAttachments(_h.Task.Id.Value);

        var list = Assert.IsType<AttachmentList>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(2, list.Items.Count);
    }

    // ---- Content-Disposition ----

    [Theory]
    [InlineData("report.pdf", "attachment; filename=\"report.pdf\"; filename*=UTF-8''report.pdf")]
    [InlineData("résumé 2026.pdf", "attachment; filename=\"r_sum_ 2026.pdf\"; filename*=UTF-8''r%C3%A9sum%C3%A9%202026.pdf")]
    [InlineData("say \"hi\".txt", "attachment; filename=\"say _hi_.txt\"; filename*=UTF-8''say%20%22hi%22.txt")]
    [InlineData("../../etc/passwd", "attachment; filename=\"passwd\"; filename*=UTF-8''passwd")]
    [InlineData("a;b=c.txt", "attachment; filename=\"a_b=c.txt\"; filename*=UTF-8''a%3Bb%3Dc.txt")]
    [InlineData("100%.txt", "attachment; filename=\"100_.txt\"; filename*=UTF-8''100%25.txt")]
    [InlineData("日本語.txt", "attachment; filename=\"___.txt\"; filename*=UTF-8''%E6%97%A5%E6%9C%AC%E8%AA%9E.txt")]
    public void ContentDispositionIsEscapedByConstruction(string name, string expected)
    {
        Assert.Equal(expected, ContentDispositionHeader.Attachment(name));
    }

    [Theory]
    [InlineData("a\r\nSet-Cookie: x=1.txt")]
    [InlineData("a\nb\0c.txt")]
    [InlineData("\"; filename=\"evil.exe")]
    [InlineData("x\\\"y.txt")]
    public void NoNameCanBreakOutOfTheHeader(string name)
    {
        var header = ContentDispositionHeader.Attachment(name);

        Assert.DoesNotContain('\r', header);
        Assert.DoesNotContain('\n', header);
        Assert.DoesNotContain('\0', header);
        Assert.StartsWith("attachment; filename=\"", header, StringComparison.Ordinal);
        // exactly the two quotes around the fallback, no backslash escapes
        Assert.Equal(2, header.Count(c => c == '"'));
        Assert.DoesNotContain('\\', header);
        Assert.Equal(3, header.Split(';').Length);
        Assert.Matches("^[\\x20-\\x7E]+$", header);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankNameFallsBackToDownload(string? name)
    {
        Assert.Equal("attachment; filename=\"download\"; filename*=UTF-8''download", ContentDispositionHeader.Attachment(name));
    }

    /// <summary>A request body that throws what Kestrel throws when the request limit is crossed mid-read.</summary>
    private sealed class TooLargeStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
