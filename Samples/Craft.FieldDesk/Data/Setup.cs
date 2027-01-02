using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Craft.FieldDesk.Data;

internal static class Setup
{
    public static async Task RunAsync(IServiceProvider services, string[] args, bool development)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        DeskDb db = scope.ServiceProvider.GetRequiredService<DeskDb>();
        if (args is ["--migrate"])
        {
            await db.Database.MigrateAsync();
            return;
        }

        if (args is ["--purge-receipts"])
        {
            var store = new Craft.Idempotency.IdempotencyStore(db, TimeProvider.System);
            int removed = await store.PurgeExpiredAsync();
            Console.WriteLine($"Removed {removed} expired receipts.");
            return;
        }

        UserManager<Member> manager = scope.ServiceProvider.GetRequiredService<UserManager<Member>>();
        if (args is ["--create-user", string site, string name, string role] &&
            !string.IsNullOrWhiteSpace(site) && Enum.TryParse(role, out Position position) && Enum.IsDefined(position))
        {
            await CreateAsync(manager, site, name, position, await PasswordAsync());
            return;
        }

        if (args is not ["--seed"] || !development)
            throw new InvalidOperationException("Use --migrate or --create-user SITE USER POSITION. Seed is development only.");

        await db.Database.MigrateAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Users.AnyAsync())
            throw new InvalidOperationException("Seed requires an empty database.");

        string password = await PasswordAsync();
        Member requester = await CreateAsync(manager, "Harbor Works", "maya", Position.Requester, password);
        Member dispatcher = await CreateAsync(manager, "Harbor Works", "alex", Position.Dispatcher, password);
        Member technician = await CreateAsync(manager, "Harbor Works", "sam", Position.Technician, password);
        WorkOrders orders = scope.ServiceProvider.GetRequiredService<WorkOrders>();
        await SeedAsync("Repair the loading bay light", "Warehouse · Bay 2", "Replace the flickering overhead light.", false, 2);
        await SeedAsync("Adjust the meeting room door", "Studio · Room 4", "The door catches at the top of the frame.", false, 1);
        await SeedAsync("Replace the water filter", "Workshop · Kitchen", "The filter indicator has turned red.", false, 0);
        await SeedAsync("Check the ventilation fan", "Workshop · Bench 5", "The fan has stopped extracting air. Bench closed.", true, 1);
        await SeedAsync("Investigate ceiling leak", "Studio · Reception", "Water is collecting beside the north window.", true, 0);
        await transaction.CommitAsync();

        async Task SeedAsync(string title, string location, string details, bool urgent, int steps)
        {
            RequestForm form = new()
            {
                Title = title,
                Location = location,
                Details = details,
                Priority = urgent ? "Urgent" : "Normal",
                Dispatcher = dispatcher.Id
            };
            int number = await orders.InsertAsync(db, requester, dispatcher, form, CancellationToken.None);
            if (steps > 0)
            {
                DecisionForm assign = new()
                {
                    Revision = 1,
                    Action = "Assign",
                    Technician = technician.Id,
                    Note = "Inspect on the next maintenance round."
                };
                _ = (await orders.DecideAsync(dispatcher, number, assign, CancellationToken.None)).Value;
            }
            if (steps > 1)
            {
                DecisionForm resolve = new() { Revision = 2, Action = "Resolve", Note = "Replaced the lamp and tested the switch." };
                _ = (await orders.DecideAsync(technician, number, resolve, CancellationToken.None)).Value;
            }
        }
    }

    private static async Task<string> PasswordAsync()
    {
        if (!Console.IsInputRedirected)
            throw new InvalidOperationException("Supply the password via redirected standard input.");
        return await Console.In.ReadLineAsync() ?? throw new InvalidOperationException("Missing password.");
    }

    private static async Task<Member> CreateAsync(UserManager<Member> manager, string site, string name, Position role, string password)
    {
        Member member = new() { UserName = name, Position = role, Site = site.Trim() };
        IdentityResult result = await manager.CreateAsync(member, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
        return member;
    }
}
