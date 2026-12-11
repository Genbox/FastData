using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Recommendations;

public class GeneratedCodeViewModelTests
{
    [Fact]
    [SuppressMessage("Correctness", "IDISP013:Await in using", Justification = "The view model invokes the loader delegate only while the test's using scope keeps it alive.")]
    public async Task SelectedLanguage_LoadsEachLanguageOnceAndReportsErrors()
    {
        List<GeneratedLanguage> requests = new List<GeneratedLanguage>();
        using GeneratedCodeViewModel viewModel = new GeneratedCodeViewModel("Array", (language, _) =>
        {
            requests.Add(language);
            if (language == GeneratedLanguage.Rust)
                return Task.FromException<string>(new InvalidOperationException("no rust"));

            return Task.FromResult($"line1\nline2 {language}");
        });

        await viewModel.LoadSelectedAsync();
        Assert.Equal("line1\nline2 CSharp", viewModel.Source);
        Assert.Equal("2 lines", viewModel.LineCountText);
        Assert.Equal("FastDataLookup.cs", viewModel.SuggestedFileName);

        viewModel.SelectedLanguage = GeneratedCodeViewModel.Languages[2];
        Assert.True(viewModel.HasError);
        Assert.Contains("no rust", viewModel.Error, StringComparison.Ordinal);
        Assert.False(viewModel.HasSource);

        viewModel.SelectedLanguage = GeneratedCodeViewModel.Languages[0];
        Assert.False(viewModel.HasError);
        Assert.Equal([GeneratedLanguage.CSharp, GeneratedLanguage.Rust], requests);
    }

    [Fact]
    [SuppressMessage("Correctness", "IDISP013:Await in using", Justification = "The view model invokes the loader delegate only while the test's using scope keeps it alive.")]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the TaskCompletionSource or task being awaited; awaiting it is how the test sequences the operation.")]
    public async Task SelectedLanguage_CancelsThePreviousRequest()
    {
        TaskCompletionSource<string> first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstToken = default;
        using GeneratedCodeViewModel viewModel = new GeneratedCodeViewModel("Array", (language, token) =>
        {
            if (language == GeneratedLanguage.CSharp)
            {
                firstToken = token;
                return first.Task;
            }

            return Task.FromResult("C++ source");
        });

        Task initialLoad = viewModel.LoadSelectedAsync();
        viewModel.SelectedLanguage = GeneratedCodeViewModel.Languages[1];
        bool canceled = firstToken.IsCancellationRequested;
        first.SetResult("C# source");
        await initialLoad;

        Assert.True(canceled);
        Assert.Equal("C++ source", viewModel.Source);
        Assert.False(viewModel.IsLoading);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    [SuppressMessage("Correctness", "IDISP013:Await in using", Justification = "The view model invokes the loader delegate only while the test's using scope keeps it alive.")]
    public async Task MarkCopied_ConfirmsUntilTheSourceChanges()
    {
        using GeneratedCodeViewModel viewModel = new GeneratedCodeViewModel("Array", static (language, _) => Task.FromResult($"// {language}"));
        await viewModel.LoadSelectedAsync();
        viewModel.FileError = "Could not save";

        viewModel.MarkCopied();
        Assert.Equal("Copied", viewModel.CopyText);
        Assert.False(viewModel.HasFileError);

        viewModel.FileError = "Could not save";
        viewModel.SelectedLanguage = GeneratedCodeViewModel.Languages[1];
        await viewModel.LoadingTask;
        Assert.Equal("Copy", viewModel.CopyText);
        Assert.False(viewModel.HasFileError);
    }
}