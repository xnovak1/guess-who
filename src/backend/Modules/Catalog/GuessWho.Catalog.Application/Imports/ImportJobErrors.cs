using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Imports;

public static class ImportJobErrors
{
    public static readonly Error NotFound = Error.NotFound("import_job.not_found", "The import job does not exist.");
}
