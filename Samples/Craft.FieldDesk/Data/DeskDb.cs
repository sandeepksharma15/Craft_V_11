using Craft.Idempotency;
using Craft.Workflow;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Craft.FieldDesk.Data;

public enum Position { Requester, Dispatcher, Technician }

public sealed class Member : IdentityUser
{
    public required string Site { get; set; }
    public Position Position { get; set; }

    public WorkflowActor Actor() => new(Site, Id, permission => permission == Position.ToString());
}

public sealed class Ticket
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public required string Site { get; set; }
    public required string Requester { get; set; }
    public required string Title { get; set; }
    public required string Location { get; set; }
    public required string Details { get; set; }
    public required string Priority { get; set; }
    public required string State { get; set; }
    public string? AssignedTo { get; set; }
    public int Revision { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

public sealed class DeskDb(DbContextOptions<DeskDb> options) : IdentityUserContext<Member>(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<WorkflowEntry> Events => Set<WorkflowEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.AddOperationReceipts();
        builder.Entity<Member>().HasIndex(user => new { user.Site, user.Position });
        builder.Entity<Ticket>().HasKey(ticket => ticket.Number);
        builder.Entity<Ticket>().HasAlternateKey(ticket => ticket.Id);
        builder.Entity<Ticket>().HasIndex(ticket => new { ticket.Site, ticket.State, ticket.UpdatedUtc });
        builder.Entity<Ticket>().Property(ticket => ticket.Revision).IsConcurrencyToken();
        builder.Entity<WorkflowEntry>().HasKey(entry => new { entry.Id, entry.Revision });
        builder.Entity<WorkflowEntry>().HasOne<Ticket>().WithMany()
            .HasForeignKey(entry => entry.Id).HasPrincipalKey(ticket => ticket.Id);
    }
}
