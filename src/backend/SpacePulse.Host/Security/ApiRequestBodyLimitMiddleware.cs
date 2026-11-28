using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Http;

namespace SpacePulse.Host.Security;

/// <summary>
/// SR-BKG-12: request bodies on <c>/api/*</c> are limited to <see cref="SecurityOptions.MaxApiRequestBodyBytes"/>
/// (16 KB) — nginx's 1 MB alone is not enough. A declared larger <c>Content-Length</c> is rejected with
/// 413 <c>request.too-large</c> before anything reads the body; bodies without a length (chunked) are capped while
/// being read (server feature where available, plus a counting stream), which surfaces as the same 413 problem.
/// </summary>
internal sealed class ApiRequestBodyLimitMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            var limit = options.Value.MaxApiRequestBodyBytes;
            if (context.Request.ContentLength > limit)
            {
                return ApiProblem.WriteAsync(context, StatusCodes.Status413PayloadTooLarge, ProblemCodes.RequestTooLarge);
            }

            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
            {
                feature.MaxRequestBodySize = limit;
            }

            if (context.Request.ContentLength is null)
            {
                context.Request.Body = new LimitedReadStream(context.Request.Body, limit);
            }
        }

        return next(context);
    }

    /// <summary>Read-only wrapper that fails with a 413 <see cref="BadHttpRequestException"/> once more than the limit was read.</summary>
    private sealed class LimitedReadStream(Stream inner, long limit) : Stream
    {
        private long total;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => total;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            total += read;
            if (total > limit)
            {
                throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
            }

            return read;
        }
    }
}
