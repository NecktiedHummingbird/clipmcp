using System.Text;
using ClipMcp.Clipboard;
using ClipMcp.Imaging;
using ClipMcp.Model;
using ClipMcp.Storage;

namespace ClipMcp.Core;

/// <summary>
/// The use cases shared by the MCP tools and the UI: copy new content, and copy
/// a history entry again. The clipboard is set first; only successful copies are recorded.
/// </summary>
public sealed class ClipService(HistoryStore store, IClipboard clipboard, long maxEntryBytes)
{
    public HistoryStore Store => store;

    /// <summary>Size limit per entry; can be changed while running (settings).</summary>
    public long MaxEntryBytes { get; set; } = maxEntryBytes;

    /// <summary>Raised after new content was put on the clipboard and recorded (not for restores).</summary>
    public event Action<ClipEntry>? Copied;

    public async Task<ClipEntry> CopyAsync(CopyRequest request, CancellationToken cancellationToken = default)
    {
        var clip = await CreateClipAsync(request, cancellationToken);

        if (clip.SizeBytes > MaxEntryBytes)
        {
            throw new InvalidCopyRequestException(
                $"The content is {clip.SizeBytes:N0} bytes; the limit is {MaxEntryBytes:N0} bytes.");
        }

        await clipboard.SetAsync(new ClipboardPayload(clip.Text, clip.Html, clip.Png), cancellationToken);
        var entry = store.Add(clip);
        Copied?.Invoke(entry);
        return entry;
    }

    /// <summary>Puts a history entry on the clipboard again. Returns null if the id does not exist.</summary>
    public async Task<ClipEntry?> RestoreAsync(long id, CancellationToken cancellationToken = default)
    {
        var entry = store.Get(id);
        if (entry is null)
        {
            return null;
        }

        var payload = entry.Kind switch
        {
            ClipKind.Image => new ClipboardPayload(Png: store.GetImage(id)
                ?? throw new InvalidOperationException($"Image data of entry {id} is missing.")),
            ClipKind.Html => new ClipboardPayload(Text: entry.Text, Html: entry.Html),
            _ => new ClipboardPayload(Text: entry.Text ?? string.Empty),
        };

        await clipboard.SetAsync(payload, cancellationToken);
        store.MarkUsed(id);
        return store.Get(id);
    }

    private async Task<NewClip> CreateClipAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        var hasImagePath = !string.IsNullOrWhiteSpace(request.ImagePath);
        var hasImageBase64 = !string.IsNullOrWhiteSpace(request.ImageBase64);
        var hasHtml = !string.IsNullOrEmpty(request.Html);
        var hasText = request.Text is not null;

        if (hasImagePath && hasImageBase64)
        {
            throw new InvalidCopyRequestException("Provide either imagePath or imageBase64, not both.");
        }

        var title = string.IsNullOrWhiteSpace(request.Title) ? null : TitleGenerator.Normalize(request.Title);
        var clip = new NewClip
        {
            Title = string.Empty,
            Kind = ClipKind.Text,
            Agent = request.Agent,
            Session = request.Session,
            SessionName = request.SessionName,
            WorkingDirectory = request.WorkingDirectory,
        };

        if (hasImagePath || hasImageBase64)
        {
            if (hasText || hasHtml)
            {
                throw new InvalidCopyRequestException("An image cannot be combined with text or HTML.");
            }

            var png = hasImagePath
                ? await ReadImageFileAsync(request.ImagePath!, cancellationToken)
                : DecodeBase64(request.ImageBase64!);

            if (!PngImage.TryReadSize(png, out var width, out var height))
            {
                throw new InvalidCopyRequestException("Only PNG images are supported.");
            }

            var fileName = hasImagePath ? Path.GetFileName(request.ImagePath) : null;
            return clip with
            {
                Kind = ClipKind.Image,
                Title = title ?? TitleGenerator.ForImage(fileName, width, height),
                Png = png,
                ImageWidth = width,
                ImageHeight = height,
            };
        }

        if (hasHtml)
        {
            return clip with
            {
                Kind = ClipKind.Html,
                Title = title ?? (string.IsNullOrWhiteSpace(request.Text)
                    ? TitleGenerator.FromHtml(request.Html!)
                    : TitleGenerator.FromText(request.Text)),
                Html = request.Html,
                Text = request.Text,
            };
        }

        if (hasText)
        {
            return clip with
            {
                Kind = ClipKind.Text,
                Title = title ?? TitleGenerator.FromText(request.Text!),
                Text = request.Text,
            };
        }

        throw new InvalidCopyRequestException("Nothing to copy: provide text, html, imagePath or imageBase64.");
    }

    private async Task<byte[]> ReadImageFileAsync(string path, CancellationToken cancellationToken)
    {
        var file = new FileInfo(Path.GetFullPath(path));
        if (!file.Exists)
        {
            throw new InvalidCopyRequestException($"Image file not found: {file.FullName}");
        }

        if (file.Length > MaxEntryBytes)
        {
            throw new InvalidCopyRequestException(
                $"The image is {file.Length:N0} bytes; the limit is {MaxEntryBytes:N0} bytes.");
        }

        return await File.ReadAllBytesAsync(file.FullName, cancellationToken);
    }

    private static byte[] DecodeBase64(string value)
    {
        // Accept data URLs ("data:image/png;base64,....") as well as plain base64.
        var comma = value.IndexOf(',');
        if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma >= 0)
        {
            value = value[(comma + 1)..];
        }

        try
        {
            return Convert.FromBase64String(value.Trim());
        }
        catch (FormatException)
        {
            throw new InvalidCopyRequestException("imageBase64 is not valid base64.");
        }
    }
}
