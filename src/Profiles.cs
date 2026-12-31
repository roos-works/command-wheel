using System;
using System.Collections.Generic;

namespace CommandWiel;

/// <summary>Een kant-en-klare set knoppen voor een soort werk.</summary>
internal sealed record Profile(string Name, string Icon, string About, Func<List<CommandItem>> Create);

/// <summary>
/// De sets waaruit je bij de eerste start kiest, en later met Opnieuw beginnen in de command-editor. Namen en teksten komen in de taal van
/// dat moment in de set. Hou elke ring op ten hoogste 10 knoppen: zoveel plekken heeft een nieuw wiel.
/// </summary>
internal static class Profiles
{
    public static List<Profile> All => new()
    {
        new(L.T("Basis"), "📋", L.T("Alleen het klembord en een paar programma's van Windows"), Basic),
        new(L.T("Systeembeheer"), "🖥", L.T("Windows, gebruikers, processen, schijven en netwerk"), DefaultCommands.Create),
        new(L.T("Netwerkbeheer"), "🌐", L.T("Netwerktests, DNS, wifi, SSH en Cisco-switches"), Network),
        new(L.T("Helpdesk"), "🎧", L.T("Eerste controles, snelle oplossingen en antwoorden voor tickets"), Helpdesk),
        new(L.T("Kantoor"), "💼", L.T("Standaardteksten voor e-mail, afspraken en notulen"), Office),
        new(L.T("Klantenservice"), "💬", L.T("Standaardteksten voor chat en e-mail met klanten"), Service),
    };

    static CommandItem Cmd(string label, string command, string? desc = null, string? icon = null) => new() { Label = label, Command = command, Description = desc, Icon = icon };
    static CommandItem Group(string label, string icon, params CommandItem[] items) => new() { Label = label, Icon = icon, Items = new(items) };
    static CommandItem Text(string label, string text, string? icon = null) => new() { Label = label, Command = text, Icon = icon ?? CommandItem.TextIcon, Action = CommandItem.TextAction };
    static CommandItem Program(string label, string path) => new() { Label = label, Command = path, Action = CommandItem.ProgramAction };
    static CommandItem Rdp() => new() { Label = "RDP", Command = Ask("Server"), Icon = CommandItem.RdpIcon, Action = CommandItem.RdpAction };

    /// <summary>Een invulveld; het woord "vraag" is in elke taal hetzelfde.</summary>
    static string Ask(string name) => "{vraag:" + name + "}";

    static CommandItem Paste() => new() { Label = L.T("Klembord plakken"), Icon = "📋", Action = CommandItem.ClipboardAction, Description = L.T("Plakt wat er nu op het klembord staat") };
    static CommandItem Type() => new() { Label = L.T("Klembord typen"), Icon = "⌨", Action = CommandItem.ClipboardTypeAction, Description = L.T("Typt het klembord als echte toetsaanslagen (snelheid Normaal)") };

    static CommandItem Notepad() => Program(L.T("Kladblok"), @"%windir%\system32\notepad.exe");
    static CommandItem Calculator() => Program(L.T("Rekenmachine"), @"%windir%\system32\calc.exe");
    static CommandItem Explorer() => Program(L.T("Verkenner"), @"%windir%\explorer.exe");
    static CommandItem Regards() => Text(L.T("Groet"), L.T("Met vriendelijke groet,\n\n{vraag:Je naam}"), "✍");

    public static List<CommandItem> Basic() => new() { Paste(), Type(), Regards(), Notepad(), Calculator(), Explorer() };

    static List<CommandItem> Network()
    {
        string host = Ask("Host"), domain = Ask(L.T("Domein"));
        return new()
        {
            Cmd("ipconfig", "ipconfig", L.T("IP-adressen van alle adapters"), "📡"),
            Group(L.T("Netwerk"), "🌐",
                Cmd(L.T("IP-config (alles)"), "ipconfig /all"),
                Cmd(L.T("IP vernieuwen"), "ipconfig /renew"),
                Cmd(L.T("DNS-cache legen"), "ipconfig /flushdns"),
                Cmd(L.T("Adapters"), "Get-NetAdapter", L.T("Alleen PowerShell")),
                Cmd(L.T("Routetabel"), "route print"),
                Cmd(L.T("ARP-tabel"), "arp -a"),
                Cmd(L.T("Open poorten"), "netstat -ano")),
            Group(L.T("Testen"), "🧪",
                Cmd("Ping", "ping " + host),
                Cmd(L.T("Ping continu"), "ping " + host + " -t"),
                Cmd("Traceroute", "tracert " + host),
                Cmd("Pathping", "pathping " + host, L.T("Verlies per hop; duurt een paar minuten")),
                Cmd(L.T("Poorttest"), "Test-NetConnection " + host + " -Port " + Ask(L.T("Poort") + "=443"), L.T("Alleen PowerShell")),
                Cmd(L.T("MTU-test"), "ping " + host + " -f -l 1472", L.T("Slaagt alleen als pakketten van 1500 bytes er heel doorheen passen"))),
            Group("DNS", "🔎",
                Cmd("nslookup", "nslookup " + host),
                Cmd("MX", "nslookup -type=mx " + domain),
                Cmd("TXT / SPF", "nslookup -type=txt " + domain),
                Cmd("DMARC", "nslookup -type=txt _dmarc." + domain),
                Cmd("NS", "nslookup -type=ns " + domain),
                Cmd(L.T("Via 8.8.8.8"), "nslookup " + host + " 8.8.8.8", L.T("Vergelijk met je eigen DNS-server"))),
            Group(L.T("Wifi"), "📶",
                Cmd(L.T("Verbinding"), "netsh wlan show interfaces", L.T("Signaal, kanaal en snelheid")),
                Cmd(L.T("Netwerken"), "netsh wlan show networks mode=bssid"),
                Cmd(L.T("Stuurprogramma"), "netsh wlan show drivers"),
                Cmd(L.T("Rapport"), "netsh wlan show wlanreport", L.T("Vereist administrator"))),
            Group("Cisco IOS", "🔀",
                Cmd("Interfaces", "show ip interface brief"),
                Cmd(L.T("Poortstatus"), "show interfaces status"),
                Cmd("VLAN", "show vlan brief"),
                Cmd("Trunks", "show interfaces trunk"),
                Cmd(L.T("MAC-tabel"), "show mac address-table"),
                Cmd("CDP", "show cdp neighbors detail"),
                Cmd("Spanning tree", "show spanning-tree summary"),
                Cmd(L.T("Routes"), "show ip route"),
                Cmd("Logging", "show logging"),
                Cmd("Running config", "show running-config")),
            Cmd("SSH", "ssh " + Ask(L.T("Gebruikersnaam")) + "@" + host, icon: "🔐"),
            Rdp(),
            Paste(),
            Type(),
        };
    }

    static List<CommandItem> Helpdesk()
    {
        string user = Ask(L.T("Gebruikersnaam"));
        return new()
        {
            Group(L.T("Controle"), "🔍",
                Cmd("Hostname", "hostname"),
                Cmd("whoami", "whoami"),
                Cmd(L.T("IP-config (alles)"), "ipconfig /all"),
                Cmd(L.T("Systeeminfo"), "systeminfo"),
                Cmd(L.T("Laatste herstart"), "(Get-CimInstance Win32_OperatingSystem).LastBootUpTime", L.T("Alleen PowerShell")),
                Cmd(L.T("Schijfruimte"), "Get-PSDrive -PSProvider FileSystem", L.T("Alleen PowerShell")),
                Cmd(L.T("Entra/AD status"), "dsregcmd /status")),
            Group(L.T("Oplossen"), "🛠",
                Cmd(L.T("GPO bijwerken"), "gpupdate /force"),
                Cmd(L.T("DNS-cache legen"), "ipconfig /flushdns"),
                Cmd(L.T("Printwachtrij herstarten"), "Restart-Service Spooler", L.T("Vereist administrator")),
                Cmd("SFC scan", "sfc /scannow", L.T("Vereist administrator")),
                Cmd(L.T("DISM herstel"), "DISM /Online /Cleanup-Image /RestoreHealth", L.T("Vereist administrator")),
                Cmd(L.T("Takenlijst"), "tasklist"),
                Cmd(L.T("Herstart (60 s)"), "shutdown /r /t 60", L.T("Herstart over 60 seconden")),
                Cmd(L.T("Herstart afbreken"), "shutdown /a")),
            Group(L.T("Gebruiker"), "👤",
                Cmd(L.T("Domeingebruiker"), "net user " + user + " /domain"),
                Cmd(L.T("Ontgrendelen"), "Unlock-ADAccount -Identity " + user, L.T("PowerShell met de AD-module")),
                Cmd(L.T("Groepen"), "whoami /groups"),
                Cmd(L.T("Ingelogde gebruikers"), "query user")),
            Group(L.T("Antwoorden"), CommandItem.TextIcon,
                Text(L.T("Ontvangen"), L.T("Beste {vraag:Naam},\n\nBedankt voor je melding. We hebben hem ontvangen en gaan ermee aan de slag. Je hoort van ons zodra er nieuws is.")),
                Text(L.T("Meer informatie"), L.T("Beste {vraag:Naam},\n\nOm je goed te helpen hebben we wat meer informatie nodig:\n- Wat is de naam van je computer?\n- Sinds wanneer speelt dit?\n- Welke foutmelding zie je? Een schermafbeelding helpt.")),
                Text(L.T("Meekijken"), L.T("Beste {vraag:Naam},\n\nWe willen graag even met je meekijken. Wanneer komt dat uit? Bewaar vooraf je werk en zorg dat je bij je computer zit.")),
                Text(L.T("Herstarten"), L.T("Beste {vraag:Naam},\n\nWil je je computer opnieuw opstarten en het daarna nog eens proberen? Laat even weten of het probleem dan weg is.")),
                Text(L.T("Niet bereikt"), L.T("Beste {vraag:Naam},\n\nWe hebben je geprobeerd te bellen, maar kregen je niet te pakken. Wanneer kunnen we je het beste bereiken?")),
                Text(L.T("Opgelost"), L.T("Beste {vraag:Naam},\n\nJe melding is opgelost. Werkt het toch nog niet goed? Laat het weten, dan kijken we er opnieuw naar."))),
            Regards(),
            Rdp(),
            Paste(),
            Type(),
        };
    }

    static List<CommandItem> Office() => new()
    {
        Group(L.T("E-mail"), "✉",
            Text(L.T("Ontvangen"), L.T("Beste {vraag:Naam},\n\nBedankt voor je bericht. Ik kom er zo snel mogelijk op terug.")),
            Text(L.T("Bijlage"), L.T("Beste {vraag:Naam},\n\nIn de bijlage vind je {vraag:Document}. Heb je vragen? Laat het me weten.")),
            Text(L.T("Herinnering"), L.T("Beste {vraag:Naam},\n\nEen korte herinnering aan mijn bericht over {vraag:Onderwerp}. Kun je me laten weten hoe het ervoor staat?")),
            Text(L.T("Bedankt"), L.T("Beste {vraag:Naam},\n\nHartelijk dank voor je hulp met {vraag:Onderwerp}.")),
            Text(L.T("Afwezig"), L.T("Bedankt voor je bericht. Ik ben afwezig tot en met {vraag:Datum} en lees mijn e-mail dan niet. Voor dringende vragen kun je terecht bij {vraag:Collega}."))),
        Group(L.T("Afspraken"), "📅",
            Text(L.T("Voorstellen"), L.T("Beste {vraag:Naam},\n\nIk wil graag een afspraak maken over {vraag:Onderwerp}. Komt {vraag:Datum} om {vraag:Tijd} je uit?")),
            Text(L.T("Bevestigen"), L.T("Beste {vraag:Naam},\n\nHierbij bevestig ik onze afspraak op {vraag:Datum} om {vraag:Tijd}. Tot dan!")),
            Text(L.T("Verzetten"), L.T("Beste {vraag:Naam},\n\nHelaas kan ik niet op {vraag:Datum}. Kunnen we de afspraak verzetten naar {vraag:Nieuwe datum}?"))),
        Text(L.T("Notulen"), L.T("Overleg: {vraag:Onderwerp}\nDatum: {vraag:Datum}\nAanwezig:\n\nBesproken:\n- \n\nAfspraken (wie, wat, wanneer):\n- "), "🗒"),
        Regards(),
        Group(L.T("Programma's"), "🚀", Notepad(), Calculator(), Explorer()),
        Paste(),
        Type(),
    };

    static List<CommandItem> Service() => new()
    {
        Group(L.T("Begin"), "👋",
            Text(L.T("Welkom"), L.T("Hallo {vraag:Naam}, bedankt voor je bericht. Waarmee kan ik je helpen?")),
            Text(L.T("Gegevens"), L.T("Om je te kunnen helpen heb ik je klantnummer of bestelnummer nodig. Wil je dat sturen?")),
            Text(L.T("Moment"), L.T("Een ogenblik, ik zoek het voor je uit."))),
        Group(L.T("Afhandelen"), "✅",
            Text(L.T("Uitgezocht"), L.T("Beste {vraag:Naam},\n\nBedankt voor het wachten. Ik heb het uitgezocht: {vraag:Uitkomst}")),
            Text(L.T("Doorgestuurd"), L.T("Beste {vraag:Naam},\n\nIk heb je vraag doorgestuurd naar {vraag:Afdeling}. Zij nemen contact met je op.")),
            Text(L.T("Bestelling"), L.T("Beste {vraag:Naam},\n\nJe bestelling {vraag:Bestelnummer} is onderweg. De verwachte bezorgdatum is {vraag:Datum}.")),
            Text(L.T("Retour"), L.T("Beste {vraag:Naam},\n\nWe hebben je retour van bestelling {vraag:Bestelnummer} ontvangen. Je hoort van ons zodra die is verwerkt."))),
        Group(L.T("Klacht"), "🤝",
            Text(L.T("Excuses"), L.T("Beste {vraag:Naam},\n\nWat vervelend dat het niet goed is gegaan. Onze excuses daarvoor. Ik ga dit meteen voor je uitzoeken.")),
            Text(L.T("In behandeling"), L.T("Beste {vraag:Naam},\n\nJe klacht is bij ons in behandeling. Je hoort uiterlijk {vraag:Datum} van ons."))),
        Text(L.T("Afronden"), L.T("Kan ik verder nog iets voor je doen? Zo niet, dan wens ik je een fijne dag!"), "👍"),
        Regards(),
        Paste(),
        Type(),
    };
}
