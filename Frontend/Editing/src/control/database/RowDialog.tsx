import { useState } from 'react';

import { ApiError, api, type DatabaseColumn, type DatabaseValue, type RowValue } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconKey, IconPencil, IconTrash } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { useEditorT } from '../../i18n';
import type { Control } from '../context';
import { Whole } from './values';

/** What is typed into one column, and whether it is to hold nothing at all. */
interface Typed {
  text: string;
  nothing: boolean;
  truth: boolean;
}

/**
 * One row opened whole: each column beside its value in full - since a row
 * of ten columns does not fit a phone, and a long text does not fit a cell.
 * The full view names each column's type as well.
 *
 * It is read first, and changed only once somebody asks to: a record that
 * is wrong - a typo, a booking made twice - is its owner's to correct or
 * delete, one row at a time. The key of the row stays as it is, being what
 * tells it apart and what other tables may point to; a value too long to
 * have been read whole, or bytes, is not typed over either. Only what was
 * changed is sent, as it was typed - the database reads it as the column's
 * type, and says so in its own words where it cannot.
 */
export function RowDialog({ control, table, number, columns, row, simple, editable, kept, onChanged, onClose }: {
  control: Control;
  table: string;
  /** Which row of the table it is in the order shown, counted from one. */
  number: number;
  columns: DatabaseColumn[];
  row: DatabaseValue[];
  simple: boolean;
  /** Whether the table's rows may be changed here: a table with a key, of a lambda that is not a demo. */
  editable: boolean;
  /** Whether the lambda only keeps the database from before: its rows are deleted, never changed. */
  kept: boolean;
  /** Called once the row was changed or deleted, to read the table again. */
  onChanged: () => void;
  onClose: () => void;
}) {
  const t = useEditorT();
  const said = t.data.database;
  const toast = useToast();

  const [mode, setMode] = useState<'view' | 'edit' | 'delete'>('view');
  const [typed, setTyped] = useState<Record<string, Typed>>(() => typedOf(columns, row));
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);

  const feature = control.feature?.info.key;

  // the row is found by its key as it was read, which a key cut short or
  // held as bytes cannot be
  const key = keyOf(columns, row);
  const changeable = editable && key !== null;

  const changed = columns.filter((column, index) => typed[column.name] && differs(row[index], typed[column.name]));

  const save = async () => {
    if (!key) {
      return;
    }

    setBusy(true);
    setFailure(null);

    try {
      const values = Object.fromEntries(changed.map((column) => [column.name, valueOf(row[columns.indexOf(column)], typed[column.name])]));

      await api.database.changeRow(control.privateKey, table, { key, values }, feature);
      toast(said.saved, 'success');
      onChanged();
      onClose();
    } catch (error) {
      setFailure(error instanceof ApiError ? error.message : said.saveFailed);
    } finally {
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!key) {
      return;
    }

    setBusy(true);
    setFailure(null);

    try {
      await api.database.deleteRow(control.privateKey, table, key, feature);
      toast(said.deleted, 'success');
      onChanged();
      onClose();
    } catch (error) {
      setFailure(error instanceof ApiError ? error.message : said.deleteFailed);
      setMode('view');
    } finally {
      setBusy(false);
    }
  };

  const footer = mode === 'edit' ? (
    <>
      <button type="button" onClick={() => { setMode('view'); setTyped(typedOf(columns, row)); setFailure(null); }} className="btn-ghost" disabled={busy}>
        {said.cancel}
      </button>
      <button type="button" onClick={save} className="btn-primary" disabled={busy || changed.length === 0}>
        {said.save}
      </button>
    </>
  ) : mode === 'delete' ? (
    <>
      <span className="mr-auto text-[13px] text-slate-600 dark:text-slate-400">{said.confirmDelete}</span>
      <button type="button" onClick={() => setMode('view')} className="btn-ghost" disabled={busy}>
        {said.cancel}
      </button>
      <button type="button" onClick={remove} className="btn-danger" disabled={busy}>
        <IconTrash className="h-3.5 w-3.5" />
        {said.deleteRow}
      </button>
    </>
  ) : (
    <>
      {changeable && (
        <span className="mr-auto flex items-center gap-1">
          <button type="button" onClick={() => setMode('delete')} className="btn-danger">
            <IconTrash className="h-3.5 w-3.5" />
            {said.deleteRow}
          </button>
          {!kept && (
            <button type="button" onClick={() => setMode('edit')} className="btn-ghost">
              <IconPencil className="h-3.5 w-3.5" />
              {said.edit}
            </button>
          )}
        </span>
      )}
      <button type="button" onClick={onClose} className="btn-ghost">
        {said.close}
      </button>
    </>
  );

  return (
    <Dialog title={simple ? table : `${table} · ${said.row(number)}`} open onClose={busy ? () => undefined : onClose} wide footer={footer}>
      <dl className="divide-y divide-slate-100 dark:divide-ink-800">
        {columns.map((column, index) => {
          const value = row[index];
          const entry = typed[column.name];
          const open = mode === 'edit' && entry && !column.primaryKey;

          return (
            <div key={column.name} className="grid gap-1 py-2.5 sm:grid-cols-[10rem,minmax(0,1fr)] sm:gap-4">
              <dt className="min-w-0">
                <span className={`flex items-center gap-1 text-[13px] font-medium ${simple ? '' : 'font-mono'}`} title={column.name}>
                  {column.primaryKey && !simple && <IconKey className="h-3 w-3 shrink-0 text-amber-500" />}
                  <span className="truncate">{column.name}</span>
                </span>
                {!simple && column.type && <span className="text-[11px] uppercase tracking-wide text-slate-400">{column.type}</span>}
              </dt>
              <dd className="min-w-0">
                {open ? (
                  <Field column={column} value={value} entry={entry} simple={simple} disabled={busy}
                         onChange={(next) => setTyped((was) => ({ ...was, [column.name]: next }))} />
                ) : (
                  <>
                    <Whole value={value} friendly={simple} />
                    {mode === 'edit' && (
                      <p className="mt-0.5 text-xs text-slate-500">{column.primaryKey ? said.keyStays : said.notTyped}</p>
                    )}
                  </>
                )}
              </dd>
            </div>
          );
        })}
      </dl>

      {failure && <p className="mt-3 text-[13px] text-red-600 dark:text-red-400" role="alert">{failure}</p>}

      {editable && key === null && <p className="mt-3 text-xs text-slate-500">{said.keyUnreadable}</p>}
    </Dialog>
  );
}

/** One value typed over: a truth as a box to tick, anything else as text - and a way to empty it where the column may be. */
function Field({ column, value, entry, simple, disabled, onChange }: {
  column: DatabaseColumn;
  value: DatabaseValue;
  entry: Typed;
  simple: boolean;
  disabled: boolean;
  onChange: (next: Typed) => void;
}) {
  const said = useEditorT().data.database;
  const lines = Math.min(8, Math.max(1, entry.text.split('\n').length, Math.ceil(entry.text.length / 70)));

  return (
    <div className="space-y-1.5">
      {typeof value === 'boolean' ? (
        <label className="inline-flex items-center gap-2 text-[13px]">
          <input type="checkbox" checked={entry.truth} disabled={disabled || entry.nothing}
                 onChange={(event) => onChange({ ...entry, truth: event.target.checked })} />
          {entry.truth ? 'true' : 'false'}
        </label>
      ) : (
        <textarea
          value={entry.nothing ? '' : entry.text}
          onChange={(event) => onChange({ ...entry, text: event.target.value })}
          disabled={disabled || entry.nothing}
          rows={lines}
          aria-label={column.name}
          placeholder={entry.nothing ? (simple ? said.noValue : said.nullValue) : undefined}
          className={`field resize-y py-1.5 text-[13px] leading-relaxed ${simple ? '' : 'font-mono'}`}
        />
      )}
      {!column.notNull && (
        <label className="flex items-center gap-2 text-xs text-slate-500">
          <input type="checkbox" checked={entry.nothing} disabled={disabled}
                 onChange={(event) => onChange({ ...entry, nothing: event.target.checked })} />
          {said.noValue}
        </label>
      )}
    </div>
  );
}

/** What the fields start with: each value as it was read, where it can be typed over. */
function typedOf(columns: DatabaseColumn[], row: DatabaseValue[]): Record<string, Typed> {
  const typed: Record<string, Typed> = {};

  columns.forEach((column, index) => {
    const value = row[index];

    if (value === null) {
      typed[column.name] = { text: '', nothing: true, truth: false };
    } else if (typeof value === 'string' || typeof value === 'number') {
      typed[column.name] = { text: String(value), nothing: false, truth: false };
    } else if (typeof value === 'boolean') {
      typed[column.name] = { text: '', nothing: false, truth: value };
    }
    // a text cut short and bytes are not typed over
  });

  return typed;
}

/** The key of the row as it was read, or nothing where a part of it cannot be sent back as it was. */
function keyOf(columns: DatabaseColumn[], row: DatabaseValue[]): Record<string, RowValue> | null {
  const keys = columns.filter((column) => column.primaryKey);

  if (keys.length === 0) {
    return null;
  }

  const key: Record<string, RowValue> = {};

  for (const column of keys) {
    const value = row[columns.indexOf(column)];

    if (value === null || typeof value === 'object') {
      return null;
    }

    key[column.name] = value;
  }

  return key;
}

/** Whether what is typed is not what was read. */
function differs(value: DatabaseValue, entry: Typed): boolean {
  if (entry.nothing || value === null) {
    return entry.nothing !== (value === null) || (!entry.nothing && entry.text !== '');
  }

  return typeof value === 'boolean' ? entry.truth !== value : entry.text !== String(value);
}

/**
 * What is sent for a value typed over: nothing, a truth, a number where a
 * number was read and one was typed - and otherwise the text as typed, for
 * the database to read as the column's type.
 */
function valueOf(value: DatabaseValue, entry: Typed): RowValue {
  if (entry.nothing) {
    return null;
  }

  if (typeof value === 'boolean') {
    return entry.truth;
  }

  if (typeof value === 'number' && entry.text.trim() !== '' && Number.isFinite(Number(entry.text))) {
    return Number(entry.text);
  }

  return entry.text;
}
