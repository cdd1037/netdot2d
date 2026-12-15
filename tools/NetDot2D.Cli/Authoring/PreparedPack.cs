namespace NetDot2D.Cli.Authoring;

internal static class PreparedPack
{
    internal static void Publish(string stage, string output, PackInputs inputs)
    {
        // Build and hash everything before disturbing a previous successful build.
        inputs.Save(stage);
        if (!Directory.Exists(output))
        {
            Directory.Move(stage, output);
            return;
        }

        // Only the generated files belong to the exporter. In particular, do not
        // delete the intermediate directory or the devroot written by MSBuild.
        RequireDirectory(output);
        RequireDirectory(Path.Combine(output, "payload"));
        var changes = new Stack<(string Target, string? Backup)>();
        try
        {
            Install(PackInputs.Bindings);
            Install(PackInputs.Archive);
            Install(PackInputs.Name); // Commit the cache receipt last.
        }
        catch (Exception error)
        {
            List<Exception>? failures = null;
            while (changes.TryPop(out var change))
            {
                try
                {
                    if (change.Backup is null) File.Delete(change.Target);
                    else File.Move(change.Backup, change.Target, overwrite: true);
                }
                catch (Exception restoreError)
                {
                    (failures ??= [error]).Add(restoreError);
                }
            }
            if (failures is not null)
                throw new IOException($"Failed to restore prepared files in {output}. Backups were retained.", new AggregateException(failures));
            throw;
        }
        foreach (var change in changes)
            if (change.Backup is not null) File.Delete(change.Backup);

        void Install(string key)
        {
            var source = Path.Combine(stage, key);
            var target = Path.Combine(output, key);
            if (!File.Exists(target))
            {
                File.Move(source, target);
                changes.Push((target, null));
                return;
            }

            if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Cannot replace a linked prepared file: {target}");
            // Leaving identical files in place preserves incremental compiler inputs.
            if (inputs.Outputs.TryGetValue(key, out var digest) && PackInputs.Digest(target) == digest) return;

            string backup = target + "." + Guid.NewGuid().ToString("N") + ".bak";
            File.Replace(source, target, backup);
            changes.Push((target, backup));
        }
    }

    private static void RequireDirectory(string path)
    {
        if ((Directory.CreateDirectory(path).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Cannot prepare files through a linked directory: {path}");
    }
}
