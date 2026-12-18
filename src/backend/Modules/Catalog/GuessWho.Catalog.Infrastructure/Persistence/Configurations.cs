using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuessWho.Catalog.Infrastructure.Persistence;

internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> builder)
    {
        builder.ToTable("persons");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.DisplayName).HasMaxLength(Person.MaxNameLength).IsRequired();
        builder.Property(p => p.Aliases).IsRequired();
        builder.Property(p => p.IsActive);

        builder.ComplexProperty(p => p.Article, article =>
        {
            article.Property(a => a.Language).HasColumnName("wikipedia_language").HasMaxLength(20).IsRequired();
            article.Property(a => a.Title).HasColumnName("wikipedia_title")
                .HasMaxLength(WikipediaArticle.MaxTitleLength).IsRequired();
        });

        builder.OwnsOne(p => p.Knowledge, knowledge =>
        {
            knowledge.Property(k => k.ObjectKey).HasColumnName("knowledge_object_key").HasMaxLength(500).IsRequired();
            knowledge.Property(k => k.RevisionId).HasColumnName("knowledge_revision_id");
            knowledge.Property(k => k.Length).HasColumnName("knowledge_length");
            knowledge.Property(k => k.FetchedAt).HasColumnName("knowledge_fetched_at");
        });
        builder.Navigation(p => p.Knowledge).IsRequired(false);

        builder.OwnsOne(p => p.Summary, summary =>
        {
            summary.Property(k => k.ObjectKey).HasColumnName("summary_object_key").HasMaxLength(500).IsRequired();
            summary.Property(k => k.RevisionId).HasColumnName("summary_revision_id");
            summary.Property(k => k.Length).HasColumnName("summary_length");
            summary.Property(k => k.CreatedAt).HasColumnName("summary_created_at");
        });
        builder.Navigation(p => p.Summary).IsRequired(false);

        builder.OwnsOne(p => p.Image, image =>
        {
            image.Property(i => i.ObjectKey).HasColumnName("image_object_key").HasMaxLength(500).IsRequired();
            image.Property(i => i.ContentType).HasColumnName("image_content_type").HasMaxLength(100).IsRequired();
        });
        builder.Navigation(p => p.Image).IsRequired(false);
    }
}

internal sealed class StoredObjectConfiguration : IEntityTypeConfiguration<StoredObjectRecord>
{
    public void Configure(EntityTypeBuilder<StoredObjectRecord> builder)
    {
        builder.ToTable("stored_objects");
        builder.HasKey(o => o.Key);
        builder.Property(o => o.Key).HasMaxLength(500);
        builder.Property(o => o.Content).IsRequired();
        builder.Property(o => o.ContentType).HasMaxLength(100).IsRequired();

        // Every object belongs to a person; deleting the person deletes their texts and photo with them.
        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(o => o.PersonId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => o.PersonId);
    }
}

internal sealed class DailyPuzzleConfiguration : IEntityTypeConfiguration<DailyPuzzle>
{
    public void Configure(EntityTypeBuilder<DailyPuzzle> builder)
    {
        builder.ToTable("daily_puzzles");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("date").ValueGeneratedNever();
        builder.Ignore(p => p.Date);

        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(p => p.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => p.PersonId);
    }
}

internal sealed class PersonImportJobConfiguration : IEntityTypeConfiguration<PersonImportJob>
{
    public void Configure(EntityTypeBuilder<PersonImportJob> builder)
    {
        builder.ToTable("person_import_jobs");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.ErrorCode).HasMaxLength(PersonImportJob.MaxErrorCodeLength);
        builder.Property(j => j.ErrorDescription).HasMaxLength(PersonImportJob.MaxErrorDescriptionLength);
        builder.Ignore(j => j.IsFinished);

        // A job is only about its person; deleting the person deletes their jobs, and a worker then finds none.
        builder.HasOne<Person>()
            .WithMany()
            .HasForeignKey(j => j.PersonId)
            .OnDelete(DeleteBehavior.Cascade);

        // The latest job per person (the dashboard's import status) and the unfinished jobs (startup recovery).
        builder.HasIndex(j => new { j.PersonId, j.CreatedAt });
        builder.HasIndex(j => j.Status);
    }
}
