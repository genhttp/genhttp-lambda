import type { DatabaseTable } from '@genhttp-lambda/kit/api';
import { IconTable } from '@genhttp-lambda/kit/components/Icons';
import { useEditorT } from '../../i18n';

/**
 * The table to look into, picked from a list that opens over the page
 * rather than standing beside it: the rows get the width, which is what a
 * table of many columns needs - and a phone opens its own list.
 *
 * Each table says how much it holds, so the one with the records is found
 * without opening them all. The full view groups the views and the history
 * of the migrations apart from the tables; the simple view only has tables.
 */
export function TablePicker({ tables, current, simple, onPick }: {
  tables: DatabaseTable[];
  current: string;
  simple: boolean;
  onPick: (name: string) => void;
}) {
  const t = useEditorT();
  const said = t.data.database;
  const plain = t.data.simple;

  const option = (table: DatabaseTable) => (
    <option key={table.name} value={table.name}>
      {table.name} · {table.rows == null ? said.notCounted : simple ? plain.records(table.rows) : said.rows(table.rows)}
    </option>
  );

  const groups = [
    { label: said.tablesGroup, tables: tables.filter((table) => table.kind === 'table' && !table.migrations) },
    { label: said.viewsGroup, tables: tables.filter((table) => table.kind === 'view' && !table.migrations) },
    { label: said.migrations, tables: tables.filter((table) => table.migrations) },
  ].filter((group) => group.tables.length > 0);

  const picked = tables.find((table) => table.name === current);

  return (
    <label className="relative flex min-w-0 max-w-full items-center" title={picked?.migrations ? said.migrationsHint : undefined}>
      <span className="sr-only">{simple ? plain.database : said.contents}</span>
      <IconTable className="pointer-events-none absolute left-3 h-3.5 w-3.5 text-slate-400" />
      <select
        value={current}
        onChange={(event) => onPick(event.target.value)}
        className={`field !w-auto max-w-full truncate py-1.5 pl-8 text-[13px] ${simple ? 'font-medium' : 'font-mono'}`}
      >
        {groups.length > 1
          ? groups.map((group) => (
            <optgroup key={group.label} label={group.label}>
              {group.tables.map(option)}
            </optgroup>
          ))
          : tables.map(option)}
      </select>
    </label>
  );
}
