namespace ContentImport.ReceiverDashboard.Dashboard;

public static class DashboardPage
{
    public const string Html = """
<!doctype html>
<html lang="en">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>Content Import Receiver Dashboard</title>
    <style>
        :root {
            color-scheme: light;
            --bg: #f6f8fb;
            --panel: #ffffff;
            --text: #172033;
            --muted: #697386;
            --border: #dce2ea;
            --accent: #1f7a8c;
            --accent-strong: #135c6a;
            --accent-soft: #dff3f6;
            --danger: #b42318;
            --ok: #157347;
            --warn: #b7791f;
            --shadow: 0 14px 30px rgba(22, 34, 51, 0.08);
        }

        * {
            box-sizing: border-box;
        }

        body {
            margin: 0;
            min-width: 320px;
            background: var(--bg);
            color: var(--text);
            font-family: "Segoe UI", Arial, sans-serif;
            font-size: 16px;
        }

        main {
            width: min(1180px, calc(100% - 32px));
            margin: 0 auto;
            padding: 28px 0 40px;
        }

        .topbar {
            display: flex;
            align-items: center;
            justify-content: space-between;
            gap: 16px;
            margin-bottom: 22px;
        }

        .title {
            display: grid;
            gap: 4px;
        }

        h1,
        h2 {
            margin: 0;
            letter-spacing: 0;
        }

        h1 {
            font-size: clamp(1.5rem, 3vw, 2.2rem);
            line-height: 1.1;
        }

        h2 {
            font-size: 1.05rem;
        }

        .subtitle {
            margin: 0;
            color: var(--muted);
        }

        .actions {
            display: flex;
            align-items: center;
            gap: 12px;
        }

        .status {
            display: inline-flex;
            align-items: center;
            gap: 8px;
            min-height: 32px;
            border: 1px solid var(--border);
            border-radius: 999px;
            padding: 0 12px;
            background: var(--panel);
            color: var(--muted);
            white-space: nowrap;
        }

        .status::before {
            width: 9px;
            height: 9px;
            border-radius: 999px;
            background: var(--ok);
            content: "";
        }

        .status[data-state="Connected"]::before {
            background: var(--ok);
        }

        .status[data-state="Starting"]::before,
        .status[data-state="Connecting"]::before,
        .status[data-state="WaitingForKafka"]::before,
        .status[data-state="Reconnecting"]::before {
            background: var(--warn);
        }

        .status[data-state="Disabled"]::before,
        .status[data-state="Stopped"]::before {
            background: var(--muted);
        }

        .status[data-state="Error"]::before {
            background: var(--danger);
        }

        .connection-panel {
            margin-bottom: 16px;
        }

        .connection-grid {
            display: grid;
            grid-template-columns: repeat(4, minmax(0, 1fr));
            gap: 12px;
            margin: 0;
        }

        .connection-grid div {
            min-width: 0;
        }

        .connection-grid dt {
            margin: 0 0 6px;
            color: var(--muted);
            font-size: 0.78rem;
            font-weight: 700;
            text-transform: uppercase;
        }

        .connection-grid dd {
            overflow: hidden;
            margin: 0;
            font-weight: 700;
            text-overflow: ellipsis;
            white-space: nowrap;
        }

        .metrics {
            display: grid;
            grid-template-columns: repeat(5, minmax(0, 1fr));
            gap: 12px;
            margin-bottom: 16px;
        }

        .metric,
        .panel {
            border: 1px solid var(--border);
            border-radius: 8px;
            background: var(--panel);
            box-shadow: var(--shadow);
        }

        .metric {
            min-height: 112px;
            padding: 16px;
        }

        .label {
            margin: 0 0 10px;
            color: var(--muted);
            font-size: 0.82rem;
            font-weight: 700;
            text-transform: uppercase;
        }

        .value {
            margin: 0;
            font-size: 1.85rem;
            font-weight: 800;
            line-height: 1;
        }

        .hint {
            margin: 10px 0 0;
            color: var(--muted);
            font-size: 0.9rem;
        }

        .grid {
            display: grid;
            grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
            gap: 16px;
            margin-bottom: 16px;
        }

        .panel {
            overflow: hidden;
        }

        .panel-header {
            display: flex;
            align-items: center;
            justify-content: space-between;
            gap: 12px;
            min-height: 54px;
            border-bottom: 1px solid var(--border);
            padding: 0 16px;
        }

        .panel-body {
            padding: 14px 16px 16px;
        }

        .bar-row {
            display: grid;
            grid-template-columns: minmax(90px, 0.7fr) minmax(140px, 1fr) 60px;
            align-items: center;
            gap: 12px;
            min-height: 32px;
            color: var(--muted);
        }

        .bar-label {
            overflow: hidden;
            color: var(--text);
            font-weight: 700;
            text-overflow: ellipsis;
            white-space: nowrap;
        }

        .bar-track {
            overflow: hidden;
            height: 10px;
            border-radius: 999px;
            background: #edf1f5;
        }

        .bar-fill {
            width: var(--width);
            height: 100%;
            border-radius: inherit;
            background: var(--accent);
        }

        .empty {
            margin: 0;
            color: var(--muted);
        }

        table {
            width: 100%;
            border-collapse: collapse;
        }

        th,
        td {
            border-bottom: 1px solid var(--border);
            padding: 12px 16px;
            text-align: left;
            vertical-align: top;
        }

        th {
            color: var(--muted);
            font-size: 0.78rem;
            text-transform: uppercase;
        }

        td {
            font-size: 0.95rem;
        }

        tbody tr:last-child td {
            border-bottom: 0;
        }

        .number {
            font-variant-numeric: tabular-nums;
        }

        .failures {
            color: var(--danger);
            font-weight: 700;
        }

        @media (max-width: 920px) {
            .topbar,
            .grid {
                grid-template-columns: 1fr;
            }

            .topbar,
            .actions {
                align-items: stretch;
                flex-direction: column;
            }

            .metrics {
                grid-template-columns: repeat(2, minmax(0, 1fr));
            }

            .connection-grid {
                grid-template-columns: repeat(2, minmax(0, 1fr));
            }
        }

        @media (max-width: 620px) {
            main {
                width: min(100% - 20px, 1180px);
                padding-top: 18px;
            }

            .metrics {
                grid-template-columns: 1fr;
            }

            .connection-grid {
                grid-template-columns: 1fr;
            }

            .panel.table-panel {
                overflow-x: auto;
            }

            table {
                min-width: 760px;
            }
        }
    </style>
</head>
<body>
    <main>
        <header class="topbar">
            <div class="title">
                <h1>Receiver Performance Dashboard</h1>
                <p class="subtitle">Live view of downstream content import events consumed from Kafka.</p>
            </div>
            <div class="actions">
                <span class="status" id="status" data-state="Starting">Starting</span>
            </div>
        </header>

        <section class="panel connection-panel" aria-label="Kafka receiver connection">
            <div class="panel-header">
                <h2>Kafka Receiver</h2>
                <span class="subtitle" id="statusDetail">Preparing consumer</span>
            </div>
            <div class="panel-body">
                <dl class="connection-grid">
                    <div>
                        <dt>Broker</dt>
                        <dd id="broker">127.0.0.1:9092</dd>
                    </div>
                    <div>
                        <dt>Topic</dt>
                        <dd id="topic">content.import.completed</dd>
                    </div>
                    <div>
                        <dt>Group</dt>
                        <dd id="groupId">content-import-receiver-dashboard</dd>
                    </div>
                    <div>
                        <dt>Last Event</dt>
                        <dd id="lastMessage">No events yet</dd>
                    </div>
                </dl>
            </div>
        </section>

        <section class="metrics" aria-label="Import performance summary">
            <article class="metric">
                <p class="label">Runs</p>
                <p class="value number" id="totalRuns">0</p>
                <p class="hint">Completed import batches</p>
            </article>
            <article class="metric">
                <p class="label">Imported</p>
                <p class="value number" id="totalImported">0</p>
                <p class="hint">Content items accepted</p>
            </article>
            <article class="metric">
                <p class="label">Success Rate</p>
                <p class="value number" id="successRate">100%</p>
                <p class="hint">Imported vs failed</p>
            </article>
            <article class="metric">
                <p class="label">Avg Duration</p>
                <p class="value number" id="avgDuration">0ms</p>
                <p class="hint">Processing time per batch</p>
            </article>
            <article class="metric">
                <p class="label">Avg Throughput</p>
                <p class="value number" id="avgThroughput">0/s</p>
                <p class="hint">Items per second</p>
            </article>
        </section>

        <section class="grid" aria-label="Breakdowns">
            <article class="panel">
                <div class="panel-header">
                    <h2>Content Type Mix</h2>
                </div>
                <div class="panel-body" id="contentTypes"></div>
            </article>
            <article class="panel">
                <div class="panel-header">
                    <h2>Source Systems</h2>
                </div>
                <div class="panel-body" id="sourceSystems"></div>
            </article>
        </section>

        <section class="panel table-panel" aria-label="Recent import runs">
            <div class="panel-header">
                <h2>Recent Runs</h2>
                <span class="subtitle" id="lastUpdated">Not updated yet</span>
            </div>
            <table>
                <thead>
                    <tr>
                        <th>Received</th>
                        <th>Source</th>
                        <th>Imported</th>
                        <th>Failed</th>
                        <th>Duration</th>
                        <th>Throughput</th>
                    </tr>
                </thead>
                <tbody id="recentRuns">
                    <tr>
                        <td colspan="6" class="empty">No import events have been received yet.</td>
                    </tr>
                </tbody>
            </table>
        </section>
    </main>

    <script>
        const numberFormat = new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 });
        const percentFormat = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 });
        const timeFormat = new Intl.DateTimeFormat(undefined, {
            hour: "2-digit",
            minute: "2-digit",
            second: "2-digit"
        });

        const byId = (id) => document.getElementById(id);
        const formatNumber = (value) => numberFormat.format(value ?? 0);
        const formatDuration = (milliseconds) => `${formatNumber(milliseconds ?? 0)}ms`;
        const formatThroughput = (value) => `${formatNumber(value ?? 0)}/s`;
        const formatState = (value) => (value ?? "Unknown").replace(/([a-z])([A-Z])/g, "$1 $2");

        function setText(id, value) {
            byId(id).textContent = value;
        }

        function renderDictionary(targetId, values) {
            const target = byId(targetId);
            const entries = Object.entries(values ?? {}).sort((left, right) => right[1] - left[1]);

            if (entries.length === 0) {
                target.innerHTML = '<p class="empty">No data yet.</p>';
                return;
            }

            const maxValue = Math.max(...entries.map((entry) => entry[1]), 1);
            target.innerHTML = entries.map(([label, count]) => {
                const width = Math.max(4, Math.round((count / maxValue) * 100));
                return `
                    <div class="bar-row">
                        <span class="bar-label" title="${label}">${label}</span>
                        <span class="bar-track"><span class="bar-fill" style="--width: ${width}%"></span></span>
                        <span class="number">${formatNumber(count)}</span>
                    </div>`;
            }).join("");
        }

        function renderRecentRuns(runs) {
            const target = byId("recentRuns");

            if (!runs || runs.length === 0) {
                target.innerHTML = '<tr><td colspan="6" class="empty">No import events have been received yet.</td></tr>';
                return;
            }

            target.innerHTML = runs.map((run) => `
                <tr>
                    <td class="number">${timeFormat.format(new Date(run.receivedAtUtc))}</td>
                    <td>${run.sourceSystem}</td>
                    <td class="number">${formatNumber(run.importedCount)}</td>
                    <td class="number failures">${formatNumber(run.failedCount)}</td>
                    <td class="number">${formatDuration(run.durationMilliseconds)}</td>
                    <td class="number">${formatThroughput(run.throughputPerSecond)}</td>
                </tr>
            `).join("");
        }

        function renderReceiverStatus(receiverStatus) {
            const status = receiverStatus ?? {};
            const state = status.status ?? "Unknown";
            const statusElement = byId("status");

            statusElement.dataset.state = state;
            statusElement.textContent = formatState(state);
            setText("statusDetail", status.detail ?? "Waiting for receiver status");
            setText("broker", status.bootstrapServers ?? "Not configured");
            setText("topic", status.topic ?? "Not configured");
            setText("groupId", status.groupId ?? "Not configured");

            const lastMessage = status.lastMessageReceivedAtUtc
                ? timeFormat.format(new Date(status.lastMessageReceivedAtUtc))
                : "No events yet";
            setText("lastMessage", lastMessage);
        }

        async function refreshDashboard() {
            const response = await fetch("/api/performance");
            if (!response.ok) {
                throw new Error(`Dashboard API returned ${response.status}`);
            }

            const snapshot = await response.json();
            setText("totalRuns", formatNumber(snapshot.totalRuns));
            setText("totalImported", formatNumber(snapshot.totalImportedCount));
            setText("successRate", `${percentFormat.format(snapshot.successRatePercent)}%`);
            setText("avgDuration", formatDuration(snapshot.averageDurationMilliseconds));
            setText("avgThroughput", formatThroughput(snapshot.averageThroughputPerSecond));
            renderDictionary("contentTypes", snapshot.importedByContentType);
            renderDictionary("sourceSystems", snapshot.importedBySourceSystem);
            renderRecentRuns(snapshot.recentRuns);
            renderReceiverStatus(snapshot.receiverStatus);

            const lastUpdated = snapshot.lastUpdatedUtc
                ? `Updated ${timeFormat.format(new Date(snapshot.lastUpdatedUtc))}`
                : "Not updated yet";
            setText("lastUpdated", lastUpdated);
        }

        refreshDashboard().catch((error) => setText("status", error.message));
        setInterval(() => refreshDashboard().catch((error) => setText("status", error.message)), 3000);
    </script>
</body>
</html>
""";
}
