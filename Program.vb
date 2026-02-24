Imports System.Globalization
Imports System.IO
Imports System.Text.RegularExpressions
Imports Microsoft.Data.Sqlite

Module Program

    Private ReadOnly SectionRegex As New Regex("(?<name>[A-ZÀ-Ü0-9]+)\s*:", RegexOptions.Compiled)

    Sub Main(args As String())
        If args.Length < 2 Then
            Console.WriteLine("Uso: dotnet run -- <cartella_txt> <database.sqlite>")
            Return
        End If

        Dim folderPath As String = args(0)
        Dim dbPath As String = args(1)

        If Not Directory.Exists(folderPath) Then
            Console.WriteLine($"Cartella non trovata: {folderPath}")
            Return
        End If

        Dim txtFiles As String() = Directory.GetFiles(folderPath, "*.txt", SearchOption.TopDirectoryOnly)
        If txtFiles.Length = 0 Then
            Console.WriteLine("Nessun file .txt trovato nella cartella indicata.")
            Return
        End If

        If File.Exists(dbPath) Then
            File.Delete(dbPath)
        End If

        Using connection As New SqliteConnection($"Data Source={dbPath}")
            connection.Open()
            CreateSchema(connection)

            Dim foundSectionNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            For Each filePath As String In txtFiles
                Dim rawText As String = File.ReadAllText(filePath)
                Dim sections As List(Of MaterialSection) = ParseSections(rawText)

                For Each section In sections
                    foundSectionNames.Add(section.CampoMateriale)
                Next

                Dim lottoId As Long = InsertLotto(connection, Path.GetFileName(filePath), rawText)
                InsertSections(connection, lottoId, sections)
            Next

            InsertSectionTypes(connection, foundSectionNames)

            Console.WriteLine($"File elaborati: {txtFiles.Length}")
            Console.WriteLine($"Campi materiale trovati: {foundSectionNames.Count}")
            Console.WriteLine($"Database creato: {Path.GetFullPath(dbPath)}")
        End Using
    End Sub

    Private Sub CreateSchema(connection As SqliteConnection)
        Dim sql As String = "
CREATE TABLE Lotti (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    NomeFile TEXT NOT NULL UNIQUE,
    TestoOriginale TEXT NOT NULL
);

CREATE TABLE Materiali (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    LottoId INTEGER NOT NULL,
    Posizione INTEGER NOT NULL,
    CampoMateriale TEXT NOT NULL,
    Codice TEXT,
    Materiale TEXT,
    Spessore TEXT,
    Identificativo TEXT,
    Certificato TEXT,
    FOREIGN KEY (LottoId) REFERENCES Lotti(Id)
);

CREATE TABLE CampiMateriale (
    Nome TEXT PRIMARY KEY
);
"

        Using command As New SqliteCommand(sql, connection)
            command.ExecuteNonQuery()
        End Using
    End Sub

    Private Function ParseSections(rawText As String) As List(Of MaterialSection)
        Dim sections As New List(Of MaterialSection)()
        Dim matches As MatchCollection = SectionRegex.Matches(rawText)

        For index As Integer = 0 To matches.Count - 1
            Dim currentMatch As Match = matches(index)
            Dim sectionName As String = currentMatch.Groups("name").Value.Trim()

            Dim contentStart As Integer = currentMatch.Index + currentMatch.Length
            Dim contentEnd As Integer = If(index < matches.Count - 1, matches(index + 1).Index, rawText.Length)
            Dim sectionContent As String = rawText.Substring(contentStart, contentEnd - contentStart).Trim()

            sections.Add(New MaterialSection With {
                .CampoMateriale = sectionName,
                .Codice = ExtractField(sectionContent, "CODICE", {"MATERIALE", "SPESS", "ID", "CERT"}),
                .Materiale = ExtractField(sectionContent, "MATERIALE", {"SPESS", "ID", "CERT"}),
                .Spessore = ExtractField(sectionContent, "SPESS\\.?", {"ID", "CERT"}),
                .Identificativo = ExtractField(sectionContent, "ID", {"CERT"}),
                .Certificato = ExtractField(sectionContent, "CERT\\.?", {})
            })
        Next

        Return sections
    End Function

    Private Function ExtractField(content As String, keyPattern As String, stopWords As IEnumerable(Of String)) As String?
        Dim stopPattern As String = String.Join("|", stopWords.Select(Function(w) Regex.Escape(w) & "\\.?"))
        Dim pattern As String

        If String.IsNullOrEmpty(stopPattern) Then
            pattern = $"{keyPattern}\s*(?<value>.+)$"
        Else
            pattern = $"{keyPattern}\s*(?<value>.+?)(?=(?:{stopPattern})\s|$)"
        End If

        Dim match As Match = Regex.Match(content, pattern, RegexOptions.IgnoreCase Or RegexOptions.Singleline)
        If Not match.Success Then
            Return Nothing
        End If

        Return CleanValue(match.Groups("value").Value)
    End Function

    Private Function CleanValue(value As String) As String
        Return value.Trim().Trim("."c, ";"c, ","c)
    End Function

    Private Function InsertLotto(connection As SqliteConnection, fileName As String, rawText As String) As Long
        Using command As New SqliteCommand("INSERT INTO Lotti (NomeFile, TestoOriginale) VALUES (@nomeFile, @testo); SELECT last_insert_rowid();", connection)
            command.Parameters.AddWithValue("@nomeFile", fileName)
            command.Parameters.AddWithValue("@testo", rawText)
            Return CLng(command.ExecuteScalar())
        End Using
    End Function

    Private Sub InsertSections(connection As SqliteConnection, lottoId As Long, sections As IReadOnlyList(Of MaterialSection))
        For i As Integer = 0 To sections.Count - 1
            Dim section As MaterialSection = sections(i)
            Using command As New SqliteCommand("INSERT INTO Materiali (LottoId, Posizione, CampoMateriale, Codice, Materiale, Spessore, Identificativo, Certificato) VALUES (@lottoId, @posizione, @campo, @codice, @materiale, @spessore, @id, @cert);", connection)
                command.Parameters.AddWithValue("@lottoId", lottoId)
                command.Parameters.AddWithValue("@posizione", i + 1)
                command.Parameters.AddWithValue("@campo", section.CampoMateriale)
                command.Parameters.AddWithValue("@codice", If(section.Codice, CType(DBNull.Value, Object)))
                command.Parameters.AddWithValue("@materiale", If(section.Materiale, CType(DBNull.Value, Object)))
                command.Parameters.AddWithValue("@spessore", If(section.Spessore, CType(DBNull.Value, Object)))
                command.Parameters.AddWithValue("@id", If(section.Identificativo, CType(DBNull.Value, Object)))
                command.Parameters.AddWithValue("@cert", If(section.Certificato, CType(DBNull.Value, Object)))
                command.ExecuteNonQuery()
            End Using
        Next
    End Sub

    Private Sub InsertSectionTypes(connection As SqliteConnection, sectionNames As IEnumerable(Of String))
        For Each sectionName As String In sectionNames.OrderBy(Function(name) name, StringComparer.Create(CultureInfo.GetCultureInfo("it-IT"), ignoreCase:=True))
            Using command As New SqliteCommand("INSERT INTO CampiMateriale (Nome) VALUES (@nome);", connection)
                command.Parameters.AddWithValue("@nome", sectionName)
                command.ExecuteNonQuery()
            End Using
        Next
    End Sub

    Private Class MaterialSection
        Public Property CampoMateriale As String = String.Empty
        Public Property Codice As String?
        Public Property Materiale As String?
        Public Property Spessore As String?
        Public Property Identificativo As String?
        Public Property Certificato As String?
    End Class

End Module
