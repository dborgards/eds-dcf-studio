using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.Services;

/// <summary>Sets a report on pages. It needs fonts and a drawing library, which the application layer has.</summary>
public interface IReportPdf
{
    /// <summary>Writes <paramref name="document"/> as a PDF file.</summary>
    /// <param name="document">The report.</param>
    /// <returns>The bytes of the file.</returns>
    /// <exception cref="IOException">There is no font to write with.</exception>
    byte[] Write(ReportDocument document);
}
