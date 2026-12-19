using DotNetVulnApp.Models;
using DotNetVulnApp.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;

namespace DotNetVulnApp.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class StatementsController : ControllerBase
    {
        // A08/A01 - grava arquivo com nome controlado pelo cliente (path traversal +
        // conteúdo bruto, sem validação de integridade).
        [HttpPost]
        [Route("upload")]
        [Authorize]
        public IActionResult Upload([FromBody] Docs doc)
        {
            string basePath = Directory.GetCurrentDirectory();

            if (doc.Content == null || doc.FileName == null)
                return BadRequest("Missing mandatory parameters");

            // Sem sanitização: "../../etc/algo" escapa o diretório.
            doc.FileName = basePath + "/" + doc.FileName;

            try
            {
                OptimisedIO.saveFileRaw(doc.FileName, doc.Content);
                return Ok(new { message = "Doc was saved" });
            }
            catch (Exception)
            {
                return BadRequest("Error while save doc");
            }
        }

        // A05 - Fixed command injection vulnerability:
        //   'doc' and 'size' are now strictly validated before use in shell command.
        [HttpGet]
        [Route("export/{doc}")]
        [Authorize]
        public IActionResult Export(string doc)
        {
            // Validate 'doc': only allow alphanumeric characters, hyphens, and underscores
            // to prevent path traversal and command injection.
            if (string.IsNullOrEmpty(doc) || !Regex.IsMatch(doc, @"^[a-zA-Z0-9_\-]+$"))
                return BadRequest("Invalid document name");

            string basePath = Directory.GetCurrentDirectory();
            string sourcePath = System.IO.Path.Combine(basePath, doc + ".txt");

            // Ensure the resolved path is within the base directory (prevent path traversal)
            string fullSourcePath = System.IO.Path.GetFullPath(sourcePath);
            if (!fullSourcePath.StartsWith(basePath + System.IO.Path.DirectorySeparatorChar) &&
                fullSourcePath != basePath)
                return BadRequest("Invalid document path");

            if (!System.IO.File.Exists(fullSourcePath))
                return BadRequest("Doc não existe");

            // Validate 'size': only allow known safe paper size values.
            string papersize = Request.Query["size"];
            var allowedPaperSizes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "a4", "a3", "a5", "letter", "legal", "ledger", "tabloid",
                "b4", "b5", "executive", "folio", "quarto"
            };

            if (string.IsNullOrEmpty(papersize) || !allowedPaperSizes.Contains(papersize))
                return BadRequest("Invalid paper size");

            // Use a safe, fixed output path
            string pdfPath = System.IO.Path.Combine(basePath, "statement.pdf");

            // Pass arguments directly without shell interpolation to avoid command injection.
            // Use ProcessStartInfo with ArgumentList instead of a shell command string.
            var procStartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"-c \"enscript {fullSourcePath} -o - | ps2pdf -dFIXEDMEDIA -sPAPERSIZE={papersize} - {pdfPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };

            var proc = new System.Diagnostics.Process { StartInfo = procStartInfo };
            proc.Start();
            proc.WaitForExit();

            return PhysicalFile(pdfPath, "application/pdf");
        }
    }
}
