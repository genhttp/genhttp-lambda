import { useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';

import { api, refusedToken, type AdminOverview, type AdminStorage, type Telemetry } from '@genhttp-lambda/kit/api';
import { Chart } from '@genhttp-lambda/kit/components/Chart';
import { Ago, Section, Sparkline, StatusBadge, TierBadge } from '@genhttp-lambda/kit/ui/ui';
import { CHART_COLORS } from '@genhttp-lambda/kit/ui/palette';
import { BlockedBadge } from './LambdaDetail';
import { Fill } from './charts';
import { diskState, lambdaPage, lambdasWhere, type Access } from './context';
import { AllClear, Card, Fact, Facts, Notice, Reading, Tile, Tiles, bytes, count, duration, plural, share, since } from './parts';
import { kindLabel } from './problems';
import { UseMarks } from './uses';

/**
 * Where the operator starts: what waits for them, then the installation at a
 * glance - its lambdas, the machine, the room left - each leading on to the
 * section that has the rest. Nothing is decided here.
 */
export function DashboardSection({ access }: { access: Access }) {
  const { token, deny, dark, overview } = access;

  const [telemetry, setTelemetry] = useState<Telemetry | null>(null);
  const [storage, setStorage] = useState<AdminStorage | null>(null);

  useEffect(() => {
    const failed = (error: unknown) => refusedToken(error) && deny();

    api.telemetry(60, token, 14).then(setTelemetry).catch(failed);
    api.admin.storage(token).then(setStorage).catch(failed);
  }, [token, deny]);

  if (overview === null) {
    return (
      <Section title="Dashboard">
        <Reading what="the installation" />
      </Section>
    );
  }

  const { lambdas, disk } = overview;
  const notices = needs(overview, storage);

  const requests = telemetry?.samples.reduce((sum, s) => sum + s.requests, 0) ?? null;
  const failures = telemetry?.samples.reduce((sum, s) => sum + s.failed, 0) ?? 0;
  const pick = (kind: string) => telemetry?.events?.series.find((s) => s.kind === kind)?.counts ?? [];
  const state = diskState(disk);

  return (
    <Section title="Dashboard" hint="Pending items and installation status. Refreshes each time you return to this view.">
      <section aria-label="Needs attention" className="space-y-2">
        <h2 className="mb-2 text-sm font-medium">Needs attention</h2>
        {notices.length === 0 ? <AllClear>Nothing needs attention right now.</AllClear> : notices}
      </section>

      <div className="mt-8">
        <Tiles>
          <Tile label="Lambdas" value={count(lambdas.total)} to="/admin/lambdas"
                detail={`${count(lambdas.online)} online${lambdas.blocked > 0 ? ` · ${count(lambdas.blocked)} blocked` : ''}`} />
          <Tile label="New this week" value={count(lambdas.createdWeek)} to={lambdasWhere({ created: '7' })}
                detail={`${count(lambdas.createdDay)} today`} />
          <Tile label="Requests, last hour" value={requests === null ? '…' : count(requests)} to="/admin/server"
                detail={failures > 0 ? <span className="text-red-600 dark:text-red-400">{count(failures)} server errors</span> : 'no server errors'}>
            {telemetry && <Sparkline values={telemetry.samples.map((s) => s.requests)} label="Requests per interval over the last hour" />}
          </Tile>
          <Tile label="Free storage" value={disk ? bytes(disk.free) : 'unknown'} to="/admin/storage"
                tone={state === 'bad' ? 'bad' : state === 'warn' ? 'warn' : undefined}
                detail={disk ? `of ${bytes(disk.size)}, ${share(disk.free, disk.size)} free` : 'unavailable from host'}>
            {disk && <Fill used={disk.size - disk.free} of={disk.size} label="Disk space used" />}
          </Tile>
        </Tiles>
      </div>

      <div className="mt-6 grid gap-6 xl:grid-cols-2">
        <Card title="Newest lambdas" more={{ to: '/admin/lambdas', label: 'All lambdas' }} flush>
          {overview.newest.length === 0 ? (
            <p className="px-4 py-6 text-[13px] text-slate-500">No lambdas yet.</p>
          ) : (
            <ul className="divide-y divide-grey-300 dark:divide-ink-800">
              {overview.newest.map((lambda) => (
                <li key={lambda.publicKey} className="flex flex-wrap items-center gap-x-3 gap-y-1 px-4 py-2.5 text-[13px]">
                  <Link to={lambdaPage(lambda.publicKey)} className="min-w-0 truncate font-mono text-accent-600 hover:underline dark:text-accent-400">
                    {lambda.publicKey}
                  </Link>
                  {lambda.blocked ? <BlockedBadge /> : <StatusBadge version={lambda.activeVersion} />}
                  <TierBadge tier={lambda.tier} label={lambda.tierLabel} />
                  <UseMarks uses={lambda.uses} capabilities={lambda.capabilities} />
                  <span className="ml-auto text-slate-500"><Ago at={lambda.created} /></span>
                </li>
              ))}
            </ul>
          )}
        </Card>

        {telemetry?.events && telemetry.events.days.length > 1 ? (
          <Chart
            title="Activity (last 14 days)"
            hint="Daily counts. See Statistics for more."
            labels={telemetry.events.days.map((d) => d.slice(5))}
            dark={dark}
            format={(v) => count(v)}
            shape="step"
            height={170}
            series={[
              { label: 'Created', color: CHART_COLORS.blue, values: pick('created') },
              { label: 'Saved', color: CHART_COLORS.purple, values: pick('saved') },
              { label: 'Deployed', color: CHART_COLORS.green, values: pick('deployed') },
              { label: 'Deleted', color: CHART_COLORS.grey, values: pick('deleted') },
            ]}
          />
        ) : (
          <Card title="Activity (last 14 days)">
            <Reading what="activity" />
          </Card>
        )}

        <Card title="Server" more={{ to: '/admin/server', label: 'Server' }}>
          {telemetry ? (
            <Facts>
              <Fact label="Running for">{duration(telemetry.server.uptimeSeconds)}</Fact>
              {/* of a process shared with other installations, nothing is read */}
              {!telemetry.server.shared && (
                <>
                  <Fact label="CPU">{telemetry.latest.cpuPercentage.toFixed(1)}%</Fact>
                  <Fact label="Working set">{bytes(telemetry.latest.workingSetBytes)}</Fact>
                  <Fact label="Managed heap">{bytes(telemetry.latest.managedBytes)}</Fact>
                  <Fact label="Open sockets">{count(telemetry.traffic.openSockets)}</Fact>
                </>
              )}
              <Fact label="Engine">{telemetry.server.engine}, GenHTTP {telemetry.server.version}</Fact>
            </Facts>
          ) : (
            <Reading what="the server" />
          )}
        </Card>

        <Card title="Storage" more={{ to: '/admin/storage', label: 'Storage' }}>
          <StorageGlance storage={storage} disk={disk} />
        </Card>
      </div>
    </Section>
  );
}

/** The room on the volume, and how much of it the installation takes. */
function StorageGlance({ storage, disk }: { storage: AdminStorage | null; disk: AdminOverview['disk'] }) {
  if (!disk) {
    return <p className="text-[13px] text-slate-500">Disk size is unavailable from the host.</p>;
  }

  const ours = storage?.parts.reduce((sum, p) => sum + p.bytes, 0) ?? null;

  return (
    <Facts columns={2}>
      <Fact label="Free">{bytes(disk.free)} of {bytes(disk.size)}</Fact>
      <Fact label="Used by this installation">
        {ours === null ? '…' : <>{bytes(ours)}{storage?.measured && <span className="text-slate-500"> · measured {since(storage.measured)} ago</span>}</>}
      </Fact>
      {storage?.largest[0] && (
        <Fact label="Largest lambda">
          <Link to={lambdaPage(storage.largest[0].publicKey)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">
            {storage.largest[0].publicKey}
          </Link>{' '}
          <span className="text-slate-500">{bytes(storage.largest[0].totalBytes)}</span>
        </Fact>
      )}
      {storage && (
        <Fact label="Over storage quota">{storage.over.length === 0 ? 'none' : plural(storage.over.length, 'lambda')}</Fact>
      )}
    </Facts>
  );
}

/**
 * What waits for the operator, the most urgent first: what is wrong, then
 * what wants a decision, then what is worth knowing.
 */
function needs(overview: AdminOverview, storage: AdminStorage | null): ReactNode[] {
  const { attention, lambdas, failing, disk } = overview;

  const problems: ReactNode[] = [];
  const wanted: ReactNode[] = [];
  const info: ReactNode[] = [];

  if (attention.youAreBlocked) {
    problems.push(
      <Notice key="you" tone="problem" title="Your IP address is blocked" to="/admin/blocks" action="Blocked addresses">
        You can still access this panel, but all other routes on this server are blocked until you remove the block.
      </Notice>,
    );
  }

  const state = diskState(disk);

  if (disk && state) {
    (state === 'bad' ? problems : wanted).push(
      <Notice key="disk" tone={state === 'bad' ? 'problem' : 'wanted'} title={state === 'bad' ? 'Critically low disk space' : 'Low disk space'} to="/admin/storage" action="Storage">
        {bytes(disk.free)} of {bytes(disk.size)} free. Saves and runtime data writes will fail if the volume fills up.
      </Notice>,
    );
  }

  const open = attention.problems;

  if (open.open > 0) {
    // the lambdas first, which are what an operator opens; then what else it is about
    const others = open.kinds.filter((kind) => kind !== 'lambda-build' || open.lambdas.length === 0).map(kindLabel);

    problems.push(
      <Notice key="problems" tone="problem" title={plural(open.open, 'open problem')} to="/admin/problems" action="Problems">
        {open.lambdas.map((publicKey, i) => (
          <span key={publicKey}>
            {i > 0 && ', '}
            <Link to={lambdaPage(publicKey)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">{publicKey}</Link>
          </span>
        ))}
        {open.lambdas.length > 0 && others.length > 0 && <span className="text-slate-400"> · </span>}
        {others.join(', ')}
      </Notice>,
    );
  }

  if (failing.length > 0) {
    // what a lambda threw is logged as a warning beside the request's error line,
    // so the log is opened at warnings: the cause along with the status
    const log = failing.length === 1 ? `/admin/log?level=warn&lambda=${encodeURIComponent(failing[0].publicKey)}` : '/admin/log?level=warn';

    problems.push(
      <Notice key="failing" tone="problem" title={`${plural(failing.length, 'lambda')} returned server errors in the last hour`} to={log} action="Log">
        {failing.slice(0, 5).map((lambda, i) => (
          <span key={lambda.publicKey}>
            {i > 0 && ', '}
            <Link to={lambdaPage(lambda.publicKey)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">{lambda.publicKey}</Link>
            {' '}({count(lambda.hourFailed)} of {count(lambda.hourRequests)})
          </span>
        ))}
        {failing.length > 5 && <> and {count(failing.length - 5)} more</>}
      </Notice>,
    );
  }

  if (attention.requestsWaiting > 0) {
    wanted.push(
      <Notice key="requests" tone="wanted" title={`${plural(attention.requestsWaiting, 'request for a capability waits', 'requests for capabilities wait')} for your decision`} to="/admin/requests" action="Review">
        {attention.requestsWaitingSince && <>Oldest waiting {since(attention.requestsWaitingSince)}. </>}
        Code using what it asks for won’t compile until approved.
      </Notice>,
    );
  }

  if (storage && storage.over.length > 0) {
    wanted.push(
      <Notice key="over" tone="wanted" title={`${plural(storage.over.length, 'lambda exceeds', 'lambdas exceed')} tier storage quota`} to="/admin/storage" action="Storage">
        Existing data is kept, but new writes are blocked until usage drops below the limit (typically after a tier change or reduced quota).
      </Notice>,
    );
  }

  // what was made comes before what is about to go: new lambdas are what an
  // operator looks at, and the expiring ones go by themselves unless used
  if (lambdas.createdDay > 0) {
    // named, as the failing ones are: which they are is what decides whether to look
    const today = overview.newest.filter((lambda) => Date.now() - new Date(lambda.created).getTime() < 24 * 3_600_000);

    info.push(
      <Notice key="new" tone="info" title={`${plural(lambdas.createdDay, 'lambda', 'lambdas')} created today`} to={lambdasWhere({ created: '1' })} action="View">
        {today.length > 0 && (
          <>
            {today.slice(0, 5).map((lambda, i) => (
              <span key={lambda.publicKey}>
                {i > 0 && ', '}
                <Link to={lambdaPage(lambda.publicKey)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">{lambda.publicKey}</Link>
              </span>
            ))}
            {lambdas.createdDay > Math.min(today.length, 5) && <> and {count(lambdas.createdDay - Math.min(today.length, 5))} more</>}
          </>
        )}
      </Notice>,
    );
  }

  if (lambdas.expiring > 0) {
    info.push(
      <Notice key="expiring" tone="info" title={`${plural(lambdas.expiring, 'inactive lambda expires', 'inactive lambdas expire')} this week`} to={lambdasWhere({ state: 'expiring' })} action="View">
        {[
          lambdas.goingOffline > 0 && `${plural(lambdas.goingOffline, 'goes', 'go')} offline`,
          lambdas.removed > 0 && `${plural(lambdas.removed, 'is', 'are')} deleted`,
        ].filter(Boolean).join(', ')} within 7 days unless active.
      </Notice>,
    );
  }

  return [...problems, ...wanted, ...info];
}
