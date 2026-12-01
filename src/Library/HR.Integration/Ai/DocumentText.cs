using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;

namespace HR.Integration.Ai
{
    // Reads the plain text of a DOCX file (a zip with word/document.xml) using only built-in classes.
    public static class DocumentText
    {
        public static string FromDocx(byte[] content, int maxChars = 20000)
        {
            try
            {
                using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
                var entry = zip.GetEntry("word/document.xml");
                if (entry == null) return string.Empty;
                using var reader = new StreamReader(entry.Open());
                var xml = reader.ReadToEnd();
                xml = Regex.Replace(xml, "</w:p>", "\n");
                xml = Regex.Replace(xml, "<w:tab/>", " ");
                var text = WebUtility.HtmlDecode(Regex.Replace(xml, "<[^>]+>", ""));
                text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
                return text.Length > maxChars ? text[..maxChars] : text;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
