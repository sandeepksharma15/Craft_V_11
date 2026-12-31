            @if (_table.Name == "Category" && _table.Fields is [{ Name: "Name", Target: null, Numeric: false, Length: >= 10 }]
                && !_archived && !_examples)
            {
                <CraftButton Secondary Disabled="_busy" OnClick="AddExamplesAsync">Add 45 sample categories</CraftButton>
            }
