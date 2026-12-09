using System.Net.NetworkInformation;
using Deskify.Core.Nimbus.Sensors;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class NimbusSensorTests
{
    [Fact]
    public void Gpu_load_adds_processes_per_engine_and_takes_the_busiest()
    {
        var load = GpuLoad.Busiest(new Dictionary<string, double>
        {
            ["pid_10_luid_0x0_0xD1F4_phys_0_eng_0_engtype_3D"] = 30,
            ["pid_20_luid_0x0_0xD1F4_phys_0_eng_0_engtype_3D"] = 25,
            ["pid_10_luid_0x0_0xD1F4_phys_0_eng_3_engtype_VideoDecode"] = 40,
        });
        Assert.Equal(55, load);
        Assert.Equal(0, GpuLoad.Busiest(new Dictionary<string, double>()));
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet Controller I225-V", true)]
    [InlineData(NetworkInterfaceType.Wireless80211, "Wi-Fi 6 AX200", true)]
    [InlineData(NetworkInterfaceType.Ethernet, "Hyper-V Virtual Ethernet Adapter", false)]
    [InlineData(NetworkInterfaceType.Ethernet, "WireGuard Tunnel", false)]
    [InlineData(NetworkInterfaceType.Loopback, "Software Loopback Interface 1", false)]
    public void Only_real_adapters_count_toward_network_speed(NetworkInterfaceType type, string name, bool counts) =>
        Assert.Equal(counts, NetworkSpeed.Counts(type, name));

    [Fact]
    public void A_thermal_zone_that_never_moves_is_ignored_once_others_have_moved()
    {
        var now = new Dictionary<string, double> { ["TZ0"] = 27.8, ["TZ1"] = 24.0 };
        var seen = new Dictionary<string, (double, double)> { ["TZ0"] = (27.8, 27.8), ["TZ1"] = (21.0, 24.0) };
        Assert.Equal(27.8, CpuTemperature.Pick(now, seen, TimeSpan.FromMinutes(1)));
        Assert.Equal(24.0, CpuTemperature.Pick(now, seen, TimeSpan.FromMinutes(5)));
        Assert.Null(CpuTemperature.Pick(new Dictionary<string, double>(), seen, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void Monitor_app_temperature_prefers_the_package_sensor()
    {
        Assert.Equal(61.0, CpuTemperature.PickMonitor([("Core #1", 70.0), ("CPU Package", 61.0)]));
        Assert.Equal(55.0, CpuTemperature.PickMonitor([("Core (Tctl/Tdie)", 55.0), ("CCD1", 60.0)]));
        Assert.Equal(72.0, CpuTemperature.PickMonitor([("Core #1", 68.0), ("Core #2", 72.0)]));
        Assert.Null(CpuTemperature.PickMonitor([]));
    }

    [Fact]
    public void Wallpaper_engine_project_and_preview_are_read_from_its_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "deskify-we-" + Guid.NewGuid().ToString("N"));
        var project = Path.Combine(root, "projects", "myprojects", "rain");
        Directory.CreateDirectory(project);
        try
        {
            File.WriteAllText(Path.Combine(root, "config.json"),
                "﻿{\"someone\":{\"general\":{\"wallpaperconfig\":{\"selectedwallpapers\":{\"Monitor0\":{\"file\":\"projects/myprojects/rain/project.json\"}}}}}}");
            File.WriteAllText(Path.Combine(project, "project.json"), "{\"preview\":\"thumb.jpg\"}");
            File.WriteAllBytes(Path.Combine(project, "thumb.jpg"), [1, 2, 3]);

            var found = Deskify.Core.Nimbus.WallpaperEngine.CurrentProject(root, "nobody-matches");
            Assert.NotNull(found);
            Assert.EndsWith("project.json", found);
            Assert.Equal(Path.Combine(project, "thumb.jpg"), Deskify.Core.Nimbus.WallpaperEngine.Preview(found));
            Assert.Null(Deskify.Core.Nimbus.WallpaperEngine.CurrentProject(Path.Combine(root, "missing")));
        }
        finally { Directory.Delete(root, true); }
    }
}
