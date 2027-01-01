    private bool _saving;
    private bool _uncertain;

    private async Task CommitAsync(__Entity__Draft? draft)
    {
        if (_saving || _uncertain || _draft is null)
            return;

        if (!CanWrite)
        {
            _error = "You do not have permission to save this record.";
            return;
        }

        _saving = true;
        try
        {
            CraftDesk.WriteResult result = await Records.SaveAsync(await UserAsync(), _original?.Id ?? 0, _original?.Revision ?? 0,
                draft, _lifetime.Token);
            _error = result.Error;
            _uncertain = result.Uncertain && _original is not null;
            if (result.Uncertain && _original is null)
                _error = "Creation could not be confirmed. Save this unchanged draft again within the retry window to check the result.";
            if (_error is not null)
                return;

            await Edits.DiscardAsync();
            Cancel();
            _generation++;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            _saving = false;
        }
    }
