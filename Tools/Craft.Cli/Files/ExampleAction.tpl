    private bool _examples;

    private Task AddExamplesAsync() => RunAsync(async user =>
    {
        for (int index = 1; index <= 45; index++)
        {
            string name = $"Sample {index:000}";
            if (!Records.Duplicate("Category", "Name", name, ""))
                await Records.ApplyAsync(user, new("save", "Category", Guid.Empty, 0, new() { ["Name"] = name }), CancellationToken.None);
        }

        _examples = true;
        Select(_table);
        await LoadAsync(user);
    });
