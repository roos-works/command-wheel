using System.Collections.Generic;

namespace CommandWiel;

/// <summary>Standaardset commands die bij de eerste start in commands.json wordt gezet.</summary>
internal static class DefaultCommands
{
    public const string Info =
        "Roos Works Command Wheel – pas dit bestand aan en sla op; wijzigingen worden automatisch geladen. " +
        "Velden per item: label, icon (optioneel, bv. een emoji), command, description (optioneel), " +
        "enter (true = direct uitvoeren, false = alleen plakken, weglaten = standaardinstelling), " +
        "items (maakt er een groep/submenu van), action 'clipboard' (plakt het klembord), 'website' (command is het adres, browser en private zijn optioneel) of 'program' (command is het programma, arguments en admin zijn optioneel). Makkelijker: gebruik 'Commands bewerken' in het menu. Gebruik {vraag:Naam} in een command om eerst een waarde te laten invullen, of {cursor} om de cursor op die plek te zetten " +
        "(dan wordt er nooit automatisch Enter gegeven). Een leeg item { } is een open plek in het wiel. Maximaal 16 items per ring.";

    static CommandItem Cmd(string label, string command, string? desc = null, bool? enter = null, string? icon = null) =>
        new() { Label = label, Command = command, Description = desc, Enter = enter, Icon = icon };

    static CommandItem Group(string label, string icon, params CommandItem[] items) =>
        new() { Label = label, Icon = icon, Items = new List<CommandItem>(items) };

    public static List<CommandItem> Create() => new()
    {
        Cmd("ipconfig", "ipconfig", L.T("IP-adressen van alle adapters"), icon: "📡"),

        Group(L.T("Netwerk"), "🌐",
            Cmd(L.T("IP-config (alles)"), "ipconfig /all"),
            Cmd(L.T("DNS-cache legen"), "ipconfig /flushdns"),
            Cmd(L.T("Ping continu"), "ping 8.8.8.8 -t"),
            Cmd("Traceroute", "tracert 8.8.8.8"),
            Cmd("nslookup", "nslookup {cursor}", L.T("Vul zelf de naam in")),
            Cmd(L.T("Open poorten"), "netstat -ano"),
            Cmd(L.T("Poorttest"), "Test-NetConnection {cursor} -Port 443", L.T("Alleen PowerShell")),
            Cmd(L.T("ARP-tabel"), "arp -a")),

        Group(L.T("Systeem"), "🖥",
            Cmd(L.T("Systeeminfo"), "systeminfo"),
            Cmd("Hostname", "hostname"),
            Cmd("SFC scan", "sfc /scannow", L.T("Vereist administrator")),
            Cmd(L.T("DISM herstel"), "DISM /Online /Cleanup-Image /RestoreHealth", L.T("Vereist administrator")),
            Cmd(L.T("Herstart (60 s)"), "shutdown /r /t 60", L.T("Herstart over 60 seconden")),
            Cmd(L.T("Herstart afbreken"), "shutdown /a"),
            Cmd(L.T("Scherm leegmaken"), "cls", enter: true)),

        Group(L.T("Gebruiker & GPO"), "👤",
            Cmd("whoami", "whoami"),
            Cmd(L.T("Groepen"), "whoami /groups"),
            Cmd(L.T("GPO bijwerken"), "gpupdate /force"),
            Cmd(L.T("GPO resultaat"), "gpresult /r"),
            Cmd(L.T("Domeingebruiker"), "net user {cursor} /domain"),
            Cmd(L.T("Kerberos tickets"), "klist"),
            Cmd(L.T("Entra/AD status"), "dsregcmd /status")),

        Group(L.T("Processen"), "⚙",
            Cmd(L.T("Takenlijst"), "tasklist"),
            Cmd(L.T("Proces stoppen"), "taskkill /f /im {cursor}"),
            Cmd("Top 15 CPU", "Get-Process | Sort-Object CPU -Descending | Select-Object -First 15", L.T("Alleen PowerShell")),
            Cmd(L.T("Draaiende services"), "Get-Service | Where-Object Status -eq Running", L.T("Alleen PowerShell")),
            Cmd(L.T("Service herstarten"), "Restart-Service {cursor}", L.T("Alleen PowerShell"))),

        Group(L.T("Schijf"), "💾",
            Cmd(L.T("Schijfruimte"), "Get-PSDrive -PSProvider FileSystem", L.T("Alleen PowerShell")),
            Cmd("chkdsk C:", "chkdsk C:"),
            Cmd(L.T("Grootste bestanden"),
                "Get-ChildItem -Recurse -File -ErrorAction SilentlyContinue | Sort-Object Length -Descending | Select-Object -First 20 FullName, Length",
                L.T("Alleen PowerShell, vanuit huidige map"))),

        Group("Remote", "🔐",
            Cmd("RDP", "mstsc /v:{cursor}"),
            Cmd(L.T("PS-sessie"), "Enter-PSSession -ComputerName {cursor}", L.T("Alleen PowerShell")),
            Cmd(L.T("Sessies"), "qwinsta"),
            Cmd(L.T("Ingelogde gebruikers"), "query user")),

        new CommandItem { Label = L.T("Klembord plakken"), Icon = "📋", Action = CommandItem.ClipboardAction, Description = L.T("Plakt wat er nu op het klembord staat") },
        new CommandItem { Label = L.T("Klembord typen"), Icon = "⌨", Action = CommandItem.ClipboardTypeAction, Description = L.T("Typt het klembord als echte toetsaanslagen (snelheid Normaal)") },
    };
}
