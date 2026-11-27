using Clipber.ViewModels;
using Xunit;

namespace Clipber.Tests;

public class SettingsViewModelTests
{
    private readonly FakeStorage _storage = new();

    private async Task<SettingsViewModel> CreateAsync()
    {
        var vm = new SettingsViewModel(_storage);
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Theme_defaults_to_Light()
        => Assert.Equal("Light", (await CreateAsync()).Theme);

    [Theory]
    [InlineData("Days", null, false)]
    [InlineData("Days", 0, false)]
    [InlineData("Days", 30, true)]
    [InlineData("Count", null, false)]
    [InlineData("Count", 0, false)]
    [InlineData("Count", 30, true)]
    public async Task Save_disabled_for_invalid_value_of_active_mode(string mode, int? value, bool canSave)
    {
        var vm = await CreateAsync();
        vm.RetentionMode = mode;
        if (mode == "Days") vm.RetentionDays = value;
        else vm.RetentionCount = value;

        Assert.Equal(canSave, vm.SaveCommand.CanExecute(null));
        Assert.Equal(canSave, vm.ValidationMessage is null);
    }

    [Fact]
    public async Task Inactive_invalid_value_does_not_block_save()
    {
        var vm = await CreateAsync();
        vm.RetentionMode = "Forever";
        vm.RetentionDays = null;
        vm.RetentionCount = 0;

        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stored_values_load_unchanged()
    {
        _storage.Settings["Theme"] = "Dark";
        _storage.Settings["RetentionDays"] = "7";

        var vm = await CreateAsync();

        Assert.Equal("Dark", vm.Theme);
        Assert.Equal(7, vm.RetentionDays);
    }

    [Fact]
    public async Task Invalid_retention_value_is_not_written()
    {
        _storage.Settings["RetentionDays"] = "7";
        var vm = await CreateAsync();
        vm.RetentionDays = null;
        vm.RetentionCount = 200;

        await vm.SaveRetentionAsync();

        Assert.Equal("7", _storage.Settings["RetentionDays"]);
        Assert.Equal("200", _storage.Settings["RetentionCount"]);
    }

    [Fact]
    public async Task Clear_history_declined_does_nothing()
    {
        var vm = await CreateAsync();
        vm.Confirm = (_, _) => Task.FromResult(false);

        // FakeStorage throws on ClearAllAsync, so reaching it would fail the test.
        await vm.ClearHistoryCommand.ExecuteAsync(null);
    }
}
