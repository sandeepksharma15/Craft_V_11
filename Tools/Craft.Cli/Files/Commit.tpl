    private async Task CommitAsync(__Entity__Draft? draft)
    {
        if (!CanWrite || !await Records.SaveAsync(await UserAsync(), _original?.Id ?? 0, _original?.Revision ?? 0,
            draft, _lifetime.Token))
        {
            _error = "Changes were not saved. Check access and refresh the record before retrying.";
            return;
        }

        await Edits.DiscardAsync();
        Cancel();
        _generation++;
    }
