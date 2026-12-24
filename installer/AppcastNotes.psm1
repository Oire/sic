#
# SIC! release notes for the appcast
# Copyright (c) 2026 Oire Software.
#
# Puts the translated release notes into an appcast that netsparkle-generate-appcast wrote, and
# signs it again, because the signature covers the file's bytes. SIC! reads the notes through
# LocalizedAppCastGenerator; copies older than 1.2 ignore them and read <description>, in English.
#

# Shared by all Oire apps, and the same as LocalizedAppCastGenerator.NotesNamespace
$NotesNamespace = "https://oire.dev/xml-namespaces/appcast"
$XmlNamespace = "http://www.w3.org/XML/1998/namespace"

# SIC! shows the notes as they are, so bold, code marks, links, headings and tags are mistakes.
# Bullets and numbers are allowed: they read well as text, and 1.1, which renders Markdown, makes
# lists of them. Issue numbers and web addresses lead nowhere in plain text: they belong in
# CHANGELOG.md.
$MarkupPattern = '(?m)\*\*|__|`|\]\(|^\s*#{1,6}\s|</?[a-zA-Z!]|(?<!\w)#\d|https?://'

# Reads changelogs\<version>\<language>.md for every language, and throws, naming every file at
# fault, unless each of them and the English changelogs\<version>.md exists, isn't empty and is
# plain text.
function Get-ReleaseNotes {
    param(
        [Parameter(Mandatory)][string]$ChangeLogPath,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string[]]$Languages
    )

    $Notes = [ordered]@{}
    $Missing = @()
    $Marked = @()
    $Files = [ordered]@{ "en" = Join-Path $ChangeLogPath "$Version.md" }

    foreach ($Language in $Languages) {
        $Files[$Language] = Join-Path (Join-Path $ChangeLogPath $Version) "$Language.md"
    }

    foreach ($Language in $Files.Keys) {
        $File = $Files[$Language]
        $Text = if (Test-Path -LiteralPath $File -PathType Leaf) { Get-Content -LiteralPath $File -Raw -Encoding UTF8 } else { "" }

        if ([string]::IsNullOrWhiteSpace($Text)) {
            $Missing += $File
        } elseif ($Text -match $MarkupPattern) {
            $Marked += "$File ($($Matches[0].Trim()))"
        } elseif ($Language -ne "en") {
            $Notes[$Language] = $Text.Replace("`r`n", "`n").Trim()
        }
    }

    if ($Missing.Count -gt 0) {
        throw "Release notes missing or empty: $($Missing -join ', ')"
    }

    if ($Marked.Count -gt 0) {
        throw "Release notes must be plain text, without Markdown, HTML, issue numbers or web addresses: $($Marked -join ', ')"
    }

    return $Notes
}

# Adds <oire:notes xml:lang="..."> for each language to the appcast's only item.
function Add-ReleaseNotes {
    param(
        [Parameter(Mandatory)][string]$AppcastPath,
        [Parameter(Mandatory)][System.Collections.IDictionary]$Notes
    )

    $Document = New-Object System.Xml.XmlDocument
    $Document.PreserveWhitespace = $true
    $Document.Load($AppcastPath)
    $Items = @($Document.SelectNodes("/rss/channel/item"))

    if ($Items.Count -ne 1) {
        throw "Expected one item in $AppcastPath, found $($Items.Count)"
    }

    foreach ($Language in $Notes.Keys) {
        $Element = $Document.CreateElement("oire", "notes", $NotesNamespace)
        $Attribute = $Document.CreateAttribute("xml", "lang", $XmlNamespace)
        $Attribute.Value = $Language
        [void]$Element.Attributes.Append($Attribute)

        # CDATA can't hold "]]>", so it is split across two sections
        $Text = $Notes[$Language].Replace("]]>", "]]`0>")
        foreach ($Part in $Text.Split([char]0)) {
            [void]$Element.AppendChild($Document.CreateCDataSection($Part))
        }

        [void]$Items[0].AppendChild($Element)
    }

    $Settings = New-Object System.Xml.XmlWriterSettings
    $Settings.Encoding = New-Object System.Text.UTF8Encoding $false
    $Settings.NewLineHandling = [System.Xml.NewLineHandling]::None
    $Writer = [System.Xml.XmlWriter]::Create($AppcastPath, $Settings)

    try {
        $Document.Save($Writer)
    } finally {
        $Writer.Dispose()
    }

    # Read back what was written, rather than trust it
    $Written = New-Object System.Xml.XmlDocument
    $Written.Load($AppcastPath)
    $Namespaces = New-Object System.Xml.XmlNamespaceManager $Written.NameTable
    $Namespaces.AddNamespace("oire", $NotesNamespace)

    foreach ($Language in $Notes.Keys) {
        $Element = $Written.SelectSingleNode("/rss/channel/item/oire:notes[@xml:lang='$Language']", $Namespaces)

        if ($null -eq $Element -or $Element.InnerText -cne $Notes[$Language]) {
            throw "The '$Language' release notes did not survive being written to $AppcastPath"
        }
    }
}

# Writes <appcast>.signature for the file as it is now, and checks it.
function Update-AppcastSignature {
    param(
        [Parameter(Mandatory)][string]$AppcastPath,
        [Parameter(Mandatory)][string]$KeyPath
    )

    $Output = (& netsparkle-generate-appcast --generate-signature $AppcastPath --key-path $KeyPath) -join "`n"

    if ($Output -notmatch "(?m)^Signature: (\S+)\s*$") {
        throw "Could not sign ${AppcastPath}: $Output"
    }

    $Signature = $Matches[1]
    [System.IO.File]::WriteAllText("$AppcastPath.signature", $Signature)

    # The tool exits with 0 for an invalid signature too, so only its text tells
    $Output = (& netsparkle-generate-appcast --verify $AppcastPath --signature $Signature --key-path $KeyPath) -join "`n"

    if ($Output -cnotmatch "(?m)^Signature valid\s*$") {
        throw "The signature of $AppcastPath does not verify: $Output"
    }
}

Export-ModuleMember -Function Get-ReleaseNotes, Add-ReleaseNotes, Update-AppcastSignature
