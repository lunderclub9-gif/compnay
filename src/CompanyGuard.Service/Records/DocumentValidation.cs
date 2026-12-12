namespace CompanyGuard.Service.Records;

public static class DocumentValidation
{
    public static readonly IReadOnlySet<string> AllowedMimeTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/jpeg",
        "image/png",
        "text/plain",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/msword",
        "application/vnd.ms-excel",
        "application/vnd.ms-powerpoint",
    };

    public static bool IsAllowed(string? mimeType, Stream content, out string detectedMimeType)
    {
        detectedMimeType = mimeType ?? "application/octet-stream";
        if (string.IsNullOrWhiteSpace(mimeType) || !AllowedMimeTypes.Contains(mimeType))
        {
            return false;
        }

        // Rewind is the caller's responsibility; this method only checks the first bytes.
        if (!content.CanSeek)
        {
            return true;
        }

        var originalPosition = content.Position;
        try
        {
            var header = new byte[8];
            var read = content.Read(header, 0, header.Length);
            content.Position = originalPosition;

            if (read >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46) // %PDF
            {
                detectedMimeType = "application/pdf";
                return mimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);
            }

            if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                detectedMimeType = "image/jpeg";
                return mimeType.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase);
            }

            if (read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
            {
                detectedMimeType = "image/png";
                return mimeType.Equals("image/png", StringComparison.OrdinalIgnoreCase);
            }

            if (read >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04)
            {
                // ZIP-based Office documents. Keep the declared Office MIME type.
                return mimeType.StartsWith("application/vnd.openxmlformats", StringComparison.OrdinalIgnoreCase)
                    || mimeType.StartsWith("application/vnd.ms-", StringComparison.OrdinalIgnoreCase);
            }

            if (mimeType.Equals("text/plain", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return true;
        }
        finally
        {
            content.Position = originalPosition;
        }
    }
}
