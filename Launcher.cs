// Copyright (C) 2026 CreCraft Studios
//
// This file is part of Hunter Reborn Launcher.
//
// Hunter Reborn Launcher is free software: you can redistribute it
// and/or modify it under the terms of the GNU General Public License
// as published by the Free Software Foundation, either version 3
// of the License, or (at your option) any later version.
//
// This program is distributed WITHOUT ANY WARRANTY.
// See the LICENSE file for details.

using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CreCraftStudios.HunterReborn.Launcher
{
    public partial class Launcher : Form
    {
        private static WebView2 browserInstance;

#if DEBUG
        private readonly Uri LANDING_URL = new Uri("http://localhost:81");
#else
        private readonly Uri LANDING_URL = new Uri("https://hunterreborn.crecraftstudios.com");
#endif

        private readonly static string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Nginx");
        private readonly string nginxPath = Path.Combine(path, "nginx.exe");
        private readonly string configPath = Path.Combine(path, "conf", "nginx.conf");

        private readonly Settings settings;

        public Launcher()
        {
            InitializeComponent();

            this.settings = new();

            this.InitializeWebView();
            this.InitializeNginx();
            browserInstance = this.browser;
        }

        public static WebView2 GetBrowser() {
            return browserInstance;
        }

        private void onNavigating(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
            {
                e.Cancel = true;
                return;
            }

            if (uri.Scheme.Equals(Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
                return;

            var auth = uri.GetLeftPart(UriPartial.Authority);
        }

        private async void InitializeWebView()
        {
            await this.browser.EnsureCoreWebView2Async();

#if DEBUG
            this.browser.CoreWebView2.Settings.AreDevToolsEnabled = true;
#else
            this.browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
#endif

            this.browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            this.browser.CoreWebView2.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
            this.browser.CoreWebView2.NewWindowRequested += OnNewWindowRequested;

            string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            string[] vSplit = version.Split('.');

            await this.browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync($$"""
                window.HunterReborn = {
                    launcherVersion: {
                        major: {{int.Parse(vSplit[0])}},
                        minor: {{int.Parse(vSplit[1])}},
                        patch: {{int.Parse(vSplit[2])}}
                    },
                    isVersionLower: function(currentVersion, checkAgainst) {
                        return (currentVersion.major < checkAgainst.major
                        || (currentVersion.major == checkAgainst.major && currentVersion.minor < checkAgainst.minor)
                        || (currentVersion.major == checkAgainst.major && currentVersion.minor == checkAgainst.minor && currentVersion.patch < checkAgainst.patch));
                    },
                    isLauncherOutdated: function() {
                        if (typeof HunterReborn.getLatestClientVersion !== "function")
                            return false;

                        return HunterReborn.isVersionLower(HunterReborn.launcherVersion, HunterReborn.getLatestClientVersion());
                    },
                    isUpdateRequired: function() {
                        if (typeof HunterReborn.getMinimumSupportedVersion !== "function")
                            return false;

                        const minVersion = HunterReborn.getMinimumSupportedVersion();
                        return HunterReborn.isVersionLower(HunterReborn.launcherVersion, minVersion);
                    }
                };
                """);


            this.browser.CoreWebView2.Navigate(new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "splash.html")).AbsoluteUri);

            Game game = new Game();
            Settings.JS settingsJS = new();
            this.browser.CoreWebView2.AddHostObjectToScript("GameSession", game);
            this.browser.CoreWebView2.AddHostObjectToScript("GameSettings", settingsJS);

            this.browser.CoreWebView2.AddWebResourceRequestedFilter("*launcher.js", CoreWebView2WebResourceContext.Script);

            this.browser.CoreWebView2.WebResourceRequested += OnWebResourceRequested;
            this.browser.CoreWebView2.NavigationStarting += onNavigating;
            this.browser.CoreWebView2.Navigate(this.LANDING_URL.ToString());
        }

        private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            Uri uri = new Uri(e.Uri);
            string domain = uri.Host;
            if (!domain.EndsWith("github.com") && !domain.EndsWith("forms.gle"))
                return;

            e.Handled = true;
            Process.Start(new ProcessStartInfo
            { 
                FileName = uri.AbsoluteUri,
                UseShellExecute = true,
            });
        }

        private void InitializeNginx()
        {
            Process nginx = new Process();
            nginx.StartInfo.FileName = this.nginxPath;
            nginx.StartInfo.WorkingDirectory = path;
            nginx.StartInfo.UseShellExecute = false;
            nginx.StartInfo.CreateNoWindow = true;

            nginx.StartInfo.Arguments = $"-c \"{this.configPath}\"";

            try
            {
                nginx.Start();

                nginx.EnableRaisingEvents = true;
            }
            catch (Exception err)
            {
                MessageBox.Show($"An error has occurred in launching Hunter Reborn Launcher\nPlease relaunch the launcher\n\nError Message: {err.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task StopNginx() {
            Process stop = new Process();

            stop.StartInfo.FileName = nginxPath;
            stop.StartInfo.WorkingDirectory = path;
            stop.StartInfo.UseShellExecute = false;
            stop.StartInfo.CreateNoWindow = true;

            stop.StartInfo.Arguments = $"-c \"{configPath}\" -s stop";

            try
            {
                stop.Start();
                await stop.WaitForExitAsync();
            }
            catch (Exception err) {
                Debug.WriteLine($"Error when shutting down Nginx.\n\nMessage: {err.Message}");
            }
        }

        protected async override void OnFormClosed(FormClosedEventArgs e) { 
            await this.StopNginx();

            base.OnFormClosed(e);
        }

        private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            if (!e.Request.Uri.EndsWith("/launcher.js", StringComparison.OrdinalIgnoreCase))
                return;

            string javascript = """
                   LAUNCHER = (function(){
                    let hasMapLoaded=false;

                    function selectLodge(e) {
                        const icon = e.currentTarget;
                        icon.setAttribute("data-dont-move", "");

                        const currentlySelected = document.querySelector("div.col.hunt-lodge-selected");
                        if (currentlySelected)
                            currentlySelected.classList.remove("hunt-lodge-selected");

                        const id = parseInt(icon.dataset.lodge);
                        document.getElementById(`hunt-lodge-${id}`).parentElement.classList.add("hunt-lodge-selected");

                        HUNT.game.type=0;

                        const reserve = document.querySelector(`button.reserves[data-reserve-id="${icon.dataset.reserve}"]`);
                        reserve.click();
                    }

                    function selectTent(e) {
                        const tent = e.currentTarget;
                        tent.setAttribute("data-dont-move", "");

                        const currentlySelected = document.querySelector("div.col.hunt-lodge-selected");
                        if (currentlySelected)
                            currentlySelected.classList.remove("hunt-lodge-selected");

                        const tent_guid = tent.dataset.guid;
                        document.getElementById(`hunt-lodge-${tent_guid}`).parentElement.classList.add("hunt-lodge-selected");

                        HUNT.game.type=2;
                        HUNT.game.guid = tent_guid;

                        const reserve = document.querySelector(`button.reserves[data-reserve-id="${tent.dataset.reserve}"]`);
                        reserve.click();
                    }

                    function initMap() {
                        if (hasMapLoaded)
                            return;

                        LAUNCHER.map = new WorldMap("map-container");

                        const profile = Profile.get();
                        const tents = profile.inventory.deployables["tent"] ?? [];

                        HUNT.reserves.forEach(r=>{
                            const l1 = r.lodges[0];
                            const l2 = r.lodges[1];

                            const lodge1 = LAUNCHER.map.addIcon("lodge", l1.x, l1.y);
                            const lodge2 = LAUNCHER.map.addIcon("lodge", l2.x, l2.y);

                            lodge1.dataset.lodge=0;
                            lodge2.dataset.lodge=1;
                            lodge1.dataset.reserve=r.id;
                            lodge2.dataset.reserve=r.id;
                            lodge1.id = `lodge_${l1.id}`;
                            lodge2.id = `lodge_${l2.id}`;

                            lodge1.addEventListener("click", selectLodge);
                            lodge2.addEventListener("click", selectLodge);

                            tents.forEach(tentObj=>{
                                if (!Object.hasOwn(tentObj.metadata, "reserve") && tentObj.slot!=23)
                                    return;

                                if (tentObj.metadata.reserve!=r.id)
                                    return;

                                const tent = LAUNCHER.map.addIcon("tent", (tentObj.position.x / 1000), (tentObj.position.z / 1000));
                                tent.id=`tent_${tentObj.guid}`;
                                tent.dataset.reserve=r.id;
                                tent.dataset.guid = tentObj.guid;
                                tent.setAttribute("data-tent", "");
                                tent.setAttribute("data-x", (tentObj.position.x / 1000));
                                tent.setAttribute("data-y", (tentObj.position.z / 1000));
                                tent.addEventListener("click", selectTent);
                            });

                            Object.entries(profile.inventory.deployables).forEach(([name, items]) =>{
                                if (name==="tent")
                                    return;

                                items.forEach(item =>{
                                    if (!Object.hasOwn(item.metadata, "reserve") || item.slot!=23)
                                        return;

                                        if (!Object.hasOwn(item, "position"))
                                            console.log(item);

                                    LAUNCHER.map.addIcon(name, item.position.x / 1000, item.position.z / 1000);
                                });
                            });
                        });

                        hasMapLoaded=true;
                    }

                    function openHuntMenu() {
                        const selected = document.querySelector(".menu-selected");
                        if (selected.id == "menu-hunt")
                            return;

                        initMap();

                        HUNT.initHunt();

                        selected.classList.remove("menu-selected");
                        selected.style.display="none";

                        const hunt = document.getElementById("menu-hunt");
                        hunt.classList.add("menu-selected");
                        hunt.style.display="block";
                    }

                    function isLauncher() {
                        return true;
                    }

                    document.getElementById("btn-hunt").addEventListener("click", openHuntMenu);
                    document.getElementById("btn-start-game").addEventListener("click", async function() {
                        if (!isLauncher())
                            return;

                            if (!Profile.get().isLoggedIn())
                                return;

                            const json = await chrome.webview.hostObjects.GameSession.CreateSession(HUNT.game.type, HUNT.game.start_time, HUNT.game.location, HUNT.game.reserve, HUNT.game.guid);

                            if (json=="") {
                                alert('There was an error. Please try again later');
                                return;
                            }
                     
                            const result = JSON.parse(json);
                            if (!result.success) {
                                alert('There was an error with the server. Please try again later');
                                console.log(json);
                                return;
                            }

                            const didRun = await chrome.webview.hostObjects.GameSession.LaunchGame(result.ACCESS_TOKEN, result.REFRESH_TOKEN, result.SESSION);
                            if (!didRun) {
                                alert('Failed to launch your game executable');
                                return;
                            }
                            });

                    return {
                        openHuntMenu,
                        isLauncher,
                        map: null
                    };

                })();
                """;

            byte[] bytes = Encoding.UTF8.GetBytes(javascript);
            var stream = new MemoryStream(bytes);

            var response = this.browser.CoreWebView2.Environment.CreateWebResourceResponse(
                stream,
                200,
                "OK",
                "Content-Type: application/javascript; charset=utf-8");

            e.Response = response;
        }
    }
}