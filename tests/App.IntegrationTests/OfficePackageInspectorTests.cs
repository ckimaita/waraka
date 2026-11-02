using System.IO.Compression;
using System.Text;
using App.Core.Mail;
using App.Platform.Attachments;

namespace App.IntegrationTests;

public sealed class OfficePackageInspectorTests
{
    [Theory]
    [InlineData("docx")]
    [InlineData("xlsx")]
    [InlineData("pptx")]
    public void RecognizesOnlyBoundedModernPackagesWithMatchingMetadata(string extension) => WithPackage(extension, null, (path, mime) =>
    {
        Assert.Equal(AttachmentCategory.Ordinary, OfficePackageInspector.Inspect(path, mime));
        Assert.Equal(AttachmentCategory.Unknown, OfficePackageInspector.Inspect(path, "application/octet-stream"));
    });

    [Theory]
    [InlineData("macro", AttachmentCategory.ActiveContent)]
    [InlineData("external", AttachmentCategory.ActiveContent)]
    [InlineData("object", AttachmentCategory.ActiveContent)]
    [InlineData("duplicate", AttachmentCategory.Unknown)]
    [InlineData("traversal", AttachmentCategory.Unknown)]
    [InlineData("doctype", AttachmentCategory.Unknown)]
    [InlineData("missing-root", AttachmentCategory.Unknown)]
    [InlineData("wrong-main", AttachmentCategory.Unknown)]
    [InlineData("large", AttachmentCategory.Unknown)]
    [InlineData("local-name", AttachmentCategory.Unknown)]
    public void RejectsActiveAmbiguousAndOverBudgetPackages(string variant, AttachmentCategory expected) => WithPackage("docx", variant,
        (path, mime) => Assert.Equal(expected, OfficePackageInspector.Inspect(path, mime)));

    [Fact]
    public void FormulaInspectionDoesNotSkipFollowingActiveElement() => WithPackage("xlsx", "formula-object",
        (path, mime) => Assert.Equal(AttachmentCategory.ActiveContent, OfficePackageInspector.Inspect(path, mime)));

    private static void WithPackage(string extension, string? variant, Action<string, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "waraka-office-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var path = Path.Combine(root, "fixture." + extension);
        var (main, mime, name, ns) = extension switch
        {
            "docx" => ("word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "document", "wordprocessingml"),
            "xlsx" => ("xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "workbook", "spreadsheetml"),
            _ => ("ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation", "presentation", "presentationml")
        };
        try
        {
            using (var file = File.Create(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Add(string entry, string value) { using var stream = zip.CreateEntry(entry).Open(); stream.Write(Encoding.UTF8.GetBytes(value)); }
                Add("[Content_Types].xml", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Override PartName='/" + main + "' ContentType='" + mime + ".main+xml'/></Types>");
                if (variant != "missing-root") Add("_rels/.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='" + main + "'" + (variant == "external" ? " TargetMode='External'" : "") + "/></Relationships>");
                var body = variant switch
                {
                    "object" => "<object/>",
                    "formula-object" => "<f>SUM(A1:A2)</f><object/>",
                    "large" => new string('a', 2_097_153),
                    _ => ""
                };
                Add(main, (variant == "doctype" ? "<!DOCTYPE x [<!ENTITY secret SYSTEM 'file:///never-read'>]>" : "") + "<" + (variant == "wrong-main" ? "wrong" : name) + " xmlns='http://schemas.openxmlformats.org/" + ns + "/2006/main'>" + body + "</" + (variant == "wrong-main" ? "wrong" : name) + ">");
                if (variant == "macro") Add("word/vbaProject.bin", "synthetic");
                if (variant == "duplicate") Add(main, "<duplicate/>");
                if (variant == "traversal") Add("../outside.xml", "<x/>");
            }
            if (variant == "local-name")
            {
                var bytes = File.ReadAllBytes(path); bytes[30] ^= 1; File.WriteAllBytes(path, bytes);
            }
            check(path, mime);
        }
        finally { File.Delete(path); Directory.Delete(root); }
    }
}
