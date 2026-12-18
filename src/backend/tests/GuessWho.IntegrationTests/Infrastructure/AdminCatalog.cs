using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Imports;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>Adds people through the admin API and waits for their background import, as an admin watching the table would.</summary>
public static class AdminCatalog
{
    public const string Persons = "/api/catalog/admin/persons";
    public const string ImportJobs = "/api/catalog/admin/import-jobs";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Creates the person, waits until their import job has finished and returns them as they are then.</summary>
    public static async Task<PersonChangeResult> CreatePersonAsync(
        HttpClient admin, PersonInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(admin);

        var response = await admin.PostAsJsonAsync(Persons, input, Json, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await WaitForImportAsync(
            admin, (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, cancellationToken))!, cancellationToken);
    }

    /// <summary>Waits for the import job a create or update queued, then reads the person again.</summary>
    public static async Task<PersonChangeResult> WaitForImportAsync(
        HttpClient admin, PersonChangeResult change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        change.Import.ShouldNotBeNull();

        var job = await WaitForJobAsync(admin, change.Import.Id, cancellationToken);
        var person = await admin.GetFromJsonAsync<PersonDetails>($"{Persons}/{change.Person.Id}", Json, cancellationToken);
        return new PersonChangeResult(person!, job);
    }

    /// <summary>Polls the job until it has succeeded or failed.</summary>
    public static async Task<ImportJobDetails> WaitForJobAsync(HttpClient admin, Guid jobId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(admin);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        while (true)
        {
            var job = await admin.GetFromJsonAsync<ImportJobDetails>($"{ImportJobs}/{jobId}", Json, timeout.Token);
            if (job!.Status is ImportJobStatus.Succeeded or ImportJobStatus.Failed)
            {
                return job;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), timeout.Token);
        }
    }
}
