import type { EditorMessages } from '../en';
import { counted, plural } from '@genhttp-lambda/kit/locales/pl/plural';

export const data: EditorMessages['data'] = {
  hint:
    'Dane z czasu działania należą do lambdy i są wspólne dla wszystkich wersji. Wdrożenia, przywracanie poprzednich wersji i aktualizacje nigdy ich nie naruszają – znikają dopiero wtedy, gdy usuniesz lambdę lub wyłączysz dany typ pamięci. Baza danych i przestrzeń robocza dzielą wspólny limit miejsca.',
  featureHint:
    'Ten szkic korzysta z odizolowanej kopii danych twojej aplikacji, dzięki czemu testy w podglądzie nigdy nie wpływają na bieżące wpisy. Kopia znika po zakończeniu lub odrzuceniu szkicu.',
  recopy: 'Zresetuj dane testowe',
  recopyTitle: 'Zastąp dane testowe świeżą kopią bieżących danych',
  recopyConfirm: 'Zresetować dane testowe?',
  recopyText:
    'Wszystko, co zapisano w podglądzie, zostanie zastąpione świeżą kopią bieżących danych twojej aplikacji. Bieżące dane pozostaną nienaruszone.',
  keepCopy: 'Zachowaj obecną kopię',
  recopied: 'Zresetowano dane testowe do świeżej kopii.',
  recopyFailed: 'Nie udało się zresetować danych testowych.',
  copyContents: 'Zawartość danych testowych',
  kinds: {
    database: {
      name: 'Baza danych',
      count: (items) => counted(items, 'tabela', 'tabele', 'tabel'),
    },
    workspace: {
      name: 'Obszar roboczy',
      count: (items) => `${items} ${items === 1 ? 'plik' : [2, 3, 4].includes(items % 10) && ![12, 13, 14].includes(items % 100) ? 'pliki' : 'plików'}`,
    },
    secrets: {
      name: 'Sekrety',
      count: (items) => `${items} ${items === 1 ? 'sekret' : [2, 3, 4].includes(items % 10) && ![12, 13, 14].includes(items % 100) ? 'sekrety' : 'sekretów'}`,
    },
  },
  readFailed: 'Nie udało się wczytać danych.',
  demo: 'Dane demonstracyjne (tylko do odczytu).',
  kept: 'Ta lambda nie może już z tego korzystać, więc nic nowego nie zostanie dodane. To, co zapisała wcześniej, nadal możesz przeglądać, pobierać i usuwać. Wyłączenie tego w sekcji Możliwości usuwa wszystko.',
  contents: 'Pliki w przestrzeni roboczej',
  browse: 'Pliki',
  offBrowse: 'Przestrzeń robocza jest wyłączona; żadne pliki nie są przechowywane.',
  missingDot: 'Kod wymaga sekretu, który nie jest ustawiony',

  database: {
    contents: 'Tabele',
    copyContents: 'Tabele w danych testowych',
    written: 'Zapisane przez twoją aplikację. Otwórz wiersz, żeby go poprawić lub usunąć.',
    writtenKept: 'Zapisane przez twoją aplikację. Otwórz wiersz, żeby go zobaczyć lub usunąć.',
    empty: 'Nie ma jeszcze tabel',
    emptyText: 'Tabele powstają z migracji SQL w katalogu migrations/, które Evolve stosuje przy starcie. Gdy zostaną utworzone, pojawią się tutaj.',
    offTitle: 'Baza danych jest wyłączona',
    offText: 'Włącz bazę danych, aby przechowywać uporządkowane wpisy za pomocą Entity Framework Core lub SQL.',
    offWanted: 'Twój kod korzysta z bazy danych, która jest obecnie wyłączona. Zapytania do bazy nie powiodą się, dopóki jej nie włączysz.',
    howTo: 'Użycie w kodzie',
    howToText: (code) => (
      <>
        Użyj {code('Database.GetConnectionAsync()')} dla Entity Framework Core ({code('DbContext')}) lub surowego SQL.
        Umieść migracje schematu w {code('migrations/')}, aby Evolve zastosował je przy starcie. Eksportowane projekty
        zawierają plik SQLite w {code('database/database.db')}.
      </>
    ),
    copy: 'Kopiuj',
    rows: (count) => `${count.toLocaleString()} ${plural(count, 'wiersz', 'wiersze', 'wierszy')}`,
    notCounted: 'nie policzono',
    tablesGroup: 'Tabele',
    viewsGroup: 'Widoki',
    migrations: 'Migracje',
    migrationsHint: 'Wewnętrzna historia migracji śledzona przez Evolve, a nie wpisy aplikacji.',
    columns: 'Kolumny',
    primaryKey: 'klucz główny',
    required: 'wymagana',
    defaultsTo: (value) => `domyślnie ${value}`,
    untyped: 'dowolny typ',
    newestFirst: 'Od najnowszych',
    oldestFirst: 'Od najstarszych',
    sortBy: (column) => `Sortuj według ${column}`,
    page: (from, to, total) => `${from.toLocaleString()}–${to.toLocaleString()} z ${total.toLocaleString()}`,
    previous: 'Poprzednia strona',
    next: 'Następna strona',
    reload: 'Odśwież',
    readFailed: 'Nie udało się odczytać tej tabeli.',
    noRows: 'W tej tabeli nie ma jeszcze wierszy.',
    pick: 'Wybierz tabelę, aby przejrzeć jej wiersze.',
    nullValue: 'NULL',
    bytes: (size) => `bajty · ${size}`,
    cut: (length) => `… łącznie ${length.toLocaleString()} ${plural(length, 'znak', 'znaki', 'znaków')}`,
    row: (number) => `Wiersz ${number.toLocaleString()}`,
    openRow: 'Pokaż cały wiersz',
    close: 'Zamknij',
    edit: 'Edytuj',
    save: 'Zapisz',
    cancel: 'Anuluj',
    deleteRow: 'Usuń',
    confirmDelete: 'Usunąć ten wiersz? Tego nie można cofnąć.',
    saved: 'Wiersz zapisany.',
    deleted: 'Wiersz usunięty.',
    saveFailed: 'Nie udało się zapisać wiersza.',
    deleteFailed: 'Nie udało się usunąć wiersza.',
    noValue: 'Brak wartości',
    keyStays: 'Identyfikuje wiersz, więc pozostaje bez zmian.',
    notTyped: 'Zbyt długie lub nie jest tekstem: pozostaje bez zmian.',
    keyUnreadable: 'Tego wiersza nie można tu zmienić: nie udało się wczytać całego jego klucza.',
  },

  secrets: {
    add: 'Dodaj sekret',
    addTitle: 'Dodaj sekret',
    replaceTitle: (name) => `Zastąp ${name}`,
    setTitle: (name) => `Ustaw ${name}`,
    name: 'Nazwa',
    nameHint: 'Tylko litery, cyfry i podkreślenia; nazwa nie może zaczynać się od cyfry. Pod tą nazwą kod odczytuje sekret.',
    nameInvalid: 'Użyj tylko liter, cyfr i podkreśleń; nie zaczynaj od cyfry.',
    nameTaken: (name) => `${name} już istnieje. Zapisanie nadpisze jego wartość.`,
    value: 'Wartość',
    valuePlaceholder: 'Wklej klucz API, hasło lub token',
    show: 'Pokaż',
    hide: 'Ukryj',
    sealed: 'Po zapisaniu wartości nie będzie można ponownie wyświetlić – ani tobie, ani żadnemu agentowi. Odczytać ją może tylko twój kod.',
    inDraft: 'Dotyczy tylko danych testowych tego szkicu. Sekrety działającej aplikacji pozostają bez zmian.',
    save: 'Zapisz',
    cancel: 'Anuluj',
    saved: (name) => `Zapisano sekret ${name}. Twój kod odczyta go przy następnym żądaniu.`,
    saveFailed: 'Nie udało się zapisać sekretu.',
    replace: 'Zastąp',
    replaceHint: 'Ustaw nową wartość',
    delete: (name) => `Usuń ${name}`,
    deleteTitle: (name) => `Usunąć ${name}?`,
    deleteUsed: 'Twój kod odczytuje ten sekret, więc korzystające z niego funkcje przestaną działać, dopóki nie ustawisz go ponownie.',
    deleteUnused: 'Obecnie nieużywany w twoim kodzie.',
    deleteDraft: 'Usuwa tylko kopię testową w tym szkicu.',
    deleteConfirm: 'Usuń',
    deleted: (name) => `Usunięto sekret ${name}.`,
    deleteFailed: 'Nie udało się usunąć sekretu.',
    used: 'używany w kodzie',
    usedHint: 'Odczytywany przez Secret.ReadAsync lub Secret.ExistsAsync.',
    unused: 'nieużywany w kodzie',
    unusedHint: 'Żaden kod nie odwołuje się obecnie do tej nazwy. Sprawdź pisownię, jeśli sekret powinien być używany.',
    set: (when) => <>ustawiono {when}</>,
    hidden: 'Zaszyfrowany i ukryty',
    missingTitle: (count) =>
      count === 1
        ? '1 wymagany sekret nie jest ustawiony'
        : count % 10 >= 2 && count % 10 <= 4 && (count % 100 < 10 || count % 100 >= 20)
          ? `${count} wymagane sekrety nie są ustawione`
          : `${count} wymaganych sekretów nie jest ustawionych`,
    missingText: (count) =>
      count === 1
        ? 'Kod, który go odczytuje, nie zadziała, dopóki nie ustawisz wartości.'
        : 'Kod, który je odczytuje, nie zadziała, dopóki nie ustawisz wartości.',
    contents: 'Zapisane sekrety',
    copyContents: 'Sekrety w danych testowych',
    setIt: 'Ustaw wartość',
    optionalTitle: 'Opcjonalne',
    optionalText: 'Twój kod sprawdza te sekrety, ale działa również bez nich.',
    empty: 'Nie ma jeszcze sekretów',
    emptyText: 'Przechowuj tutaj klucze API, hasła i tokeny zamiast wpisywać je bezpośrednio w plikach źródłowych.',
    howTo: 'Użycie w kodzie',
    howToText: (code) => (
      <>
        Użyj {code('Secret.ReadAsync("NAME")')}, aby odczytać wartość, oraz {code('Secret.ExistsAsync("NAME")')}, aby
        sprawdzić, czy została skonfigurowana. Wyeksportowane projekty odczytują standardowe zmienne środowiskowe o tych
        samych nazwach.
      </>
    ),
    copy: 'Kopiuj',
    offTitle: 'Sekrety są wyłączone',
    offText: 'Włącz sekrety, aby przechowywać zaszyfrowane klucze API i hasła, które odczytać może tylko twój kod.',
    offWanted: (names) => <>Twój kod odwołuje się do {names}. Włącz sekrety, aby je skonfigurować.</>,
    readFailed: 'Nie udało się wczytać sekretów.',
  },

  simple: {
    hint: 'Wszystko, co przechowuje twoja aplikacja (wpisy, zapisane pliki i klucze). Te dane pozostają bezpieczne przy aktualizacjach.',
    workspace: 'Zapisane przez aplikację',
    workspaceText: 'Pliki utworzone lub przesłane podczas korzystania z aplikacji, takie jak zdjęcia i dokumenty.',
    workspaceSize: (files, size) => `${files}, ${size}`,
    more: (count) => `i jeszcze ${count}`,
    database: 'Wpisy',
    databaseText: 'Wpisy zapisywane przez aplikację, np. zgłoszenia, głosy i rezerwacje. Wszystkie wpisy pozostają nienaruszone przy każdej aktualizacji aplikacji.',
    records: (count) => `${count.toLocaleString()} ${plural(count, 'wpis', 'wpisy', 'wpisów')}`,
    noRecords: 'Nie zapisano jeszcze żadnych wpisów.',
    secrets: 'Klucze i hasła',
    secretsText: 'Dane dostępowe, których twoja aplikacja używa w innych usługach. Po zapisaniu nikt nie może ich już zobaczyć – ani ty, ani agent.',
    needed: 'Wymagane przez twoją aplikację',
    enter: 'Wpisz wartość',
    change: 'Zaktualizuj',
    enterTitle: (name) => `Wpisz ${name}`,
    changeTitle: (name) => `Zaktualizuj: ${name}`,
    switchesOn: 'Zapisanie tej wartości włączy klucze i hasła dla twojej aplikacji.',
    saved: (name) => `Zapisano: ${name}. Twoja aplikacja może od razu z tego korzystać.`,
    nothing: 'Nic jeszcze nie zapisano.',
    kept: 'Twoja aplikacja nie może już z tego korzystać, więc nie zapisuje tu niczego nowego. To, co zapisała wcześniej, nadal należy do ciebie.',
  },
};
