import 'dart:async';
import 'dart:math';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:material_ui/material_ui.dart';

/// Reusable bounded UI for an already bound personal device queue.
/// The caller must own the real selected session and remove/hide this page
/// when that selection changes. This widget neither discovers profiles nor
/// creates/renews grants. It is not yet a normal application route.
class OwnAttendancePage extends StatefulWidget {
  const OwnAttendancePage({
    required this.queue,
    required this.owner,
    required this.selectionGeneration,
    this.operationId,
    this.visible = true,
    super.key,
  });

  final DeviceQueue queue;
  final PersonalOnlineSession owner;
  final int selectionGeneration;
  final String? operationId;
  final bool visible;

  @override
  State<OwnAttendancePage> createState() => _OwnAttendancePageState();
}

String _newId() {
  final random = Random.secure();
  final bytes = List.generate(16, (_) => random.nextInt(256));
  bytes[6] = (bytes[6] & 15) | 64;
  bytes[8] = (bytes[8] & 63) | 128;
  final hex = bytes.map((byte) => byte.toRadixString(16).padLeft(2, '0')).join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-'
      '${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}

class _OwnAttendancePageState extends State<OwnAttendancePage>
    with WidgetsBindingObserver {
  final _start = TextEditingController();
  final _end = TextEditingController();
  AttendanceKind _kind = AttendanceKind.work;
  String? _id;
  OwnAttendanceReadback? _value;
  ({AttendanceInstant start, AttendanceInstant end, AttendanceKind kind})? _draft;
  OrderRequest? _request;
  StreamSubscription<void>? _invalidations;
  StreamSubscription<void>? _selectionChanges;
  StreamSubscription<void>? _viewInvalidations;
  Timer? _viewTimer;
  int _epoch = 0;
  bool _active = true;
  bool _busy = false;
  String? _notice;

  bool get _eligible => mounted && _active && widget.visible &&
      widget.owner.offlineSelectionGeneration(widget.queue) ==
          widget.selectionGeneration;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    final state = WidgetsBinding.instance.lifecycleState;
    _active = state == null || state == AppLifecycleState.resumed;
    _id = widget.operationId;
    _listen();
  }

  void _listen() {
    void selectionLost() {
      if (!mounted) return;
      setState(() {
        _hide();
        _draft = null;
        _kind = AttendanceKind.work;
        _id = widget.operationId;
      });
    }
    _invalidations = widget.owner.invalidations.listen((_) => selectionLost());
    _selectionChanges = widget.owner.selectionChanges.listen((_) {
      if (!_eligible) selectionLost();
    });
    _viewInvalidations = widget.queue.attendanceViewInvalidations.listen((_) {
      if (mounted) setState(_forgetView);
    });
  }

  void _detach() {
    for (final subscription in [_invalidations, _selectionChanges, _viewInvalidations]) {
      if (subscription != null) unawaited(subscription.cancel());
    }
  }

  void _forgetView() {
    _viewTimer?.cancel();
    _viewTimer = null;
    _value = null;
    _notice = null;
  }

  // The exact operation ID and frozen draft remain on this same page after
  // temporary hiding. A previously started transaction may have committed.
  // Never claim that cancellation reversed a local or server write.
  void _hide() {
    ++_epoch;
    _request?.cancel();
    _request = null;
    _busy = false;
    _forgetView();
    _start.clear();
    _end.clear();
  }

  @override
  void didUpdateWidget(covariant OwnAttendancePage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.owner, widget.owner) ||
        !identical(oldWidget.queue, widget.queue) ||
        oldWidget.selectionGeneration != widget.selectionGeneration ||
        oldWidget.operationId != widget.operationId) {
      _detach();
      _hide();
      _draft = null;
      _kind = AttendanceKind.work;
      _id = widget.operationId;
      _listen();
    } else if (!widget.visible) {
      _hide();
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final active = state == AppLifecycleState.resumed;
    if (active == _active) return;
    if (mounted) {
      setState(() {
        _active = active;
        if (!active) _hide();
      });
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    ++_epoch;
    _request?.cancel();
    _detach();
    _viewTimer?.cancel();
    _start.dispose();
    _end.dispose();
    super.dispose();
  }

  Future<void> _perform(
    Future<OwnAttendanceReadback> Function(OrderRequest) operation,
  ) async {
    if (!_eligible || _busy) return;
    final request = OrderRequest();
    final epoch = ++_epoch;
    _request = request;
    setState(() {
      _busy = true;
      _forgetView();
    });
    try {
      final value = await operation(request);
      if (_eligible && epoch == _epoch && !request.isCancelled) {
        final remaining = value.remainingViewTime;
        if (remaining > Duration.zero) {
          setState(() => _value = value);
          _viewTimer = Timer(remaining, () {
            if (mounted && identical(_value, value)) setState(_forgetView);
          });
        } else {
          setState(() => _notice = 'Vorgang erneut prüfen.');
        }
      }
    } catch (_) {
      if (_eligible && epoch == _epoch && !request.isCancelled) {
        setState(() => _notice =
            'Aktueller Status nicht bestätigt. Vorgang erneut prüfen.');
      }
    } finally {
      if (mounted && identical(_request, request) && epoch == _epoch) {
        setState(() {
          _request = null;
          _busy = false;
        });
      }
    }
  }

  Future<void> _capture() async {
    if (!_eligible || _busy || widget.operationId != null) return;
    if (_draft == null) {
      try {
        final start = AttendanceInstant.parseExact(_start.text);
        final end = AttendanceInstant.parseExact(_end.text);
        if (start.compareTo(end) >= 0) throw const FormatException();
        final id = _newId();
        setState(() {
          _id = id;
          _draft = (start: start, end: end, kind: _kind);
        });
      } catch (_) {
        setState(() => _notice =
            'Bitte gültigen Beginn und Ende in UTC eingeben.');
        return;
      }
    }
    final draft = _draft!;
    final id = _id!;
    final queue = widget.queue;
    final owner = widget.owner;
    final generation = widget.selectionGeneration;
    await _perform((request) => queue.captureOwnAttendanceForSelection(
      login: owner, generation: generation, cancellation: request,
      operationId: id, start: draft.start, end: draft.end,
      intervals: [AttendanceInterval(draft.kind, draft.start, draft.end)],
    ));
  }

  Future<void> _read() async {
    final id = _id;
    if (id == null) return;
    final queue = widget.queue;
    final owner = widget.owner;
    final generation = widget.selectionGeneration;
    await _perform((request) => queue.readOwnAttendance(
      login: owner, generation: generation, cancellation: request,
      operationId: id,
    ));
  }

  Future<void> _deliver() async {
    final value = _value;
    if (value == null || value.remainingViewTime <= Duration.zero ||
        value.status != QueueStatus.pending) {
      return;
    }
    final queue = widget.queue;
    final owner = widget.owner;
    final generation = widget.selectionGeneration;
    await _perform((request) async {
      await queue.deliverOwnAttendance(operationId: value.operationId,
          login: owner, cancellation: request);
      // The exact immutable capture and terminal receipt are independently
      // read back; an exception or partial response is never success.
      return queue.readOwnAttendance(login: owner, generation: generation,
          cancellation: request, operationId: value.operationId);
    });
  }

  String _kindLabel(AttendanceKind kind) => switch (kind) {
    AttendanceKind.work => 'Arbeit',
    AttendanceKind.travel => 'Fahrt',
    AttendanceKind.pause => 'Pause',
  };

  @override
  Widget build(BuildContext context) {
    final eligible = _eligible;
    final retained = _value;
    final value = retained != null && retained.remainingViewTime > Duration.zero
        ? retained : null;
    final status = value?.status;
    final draft = _draft;
    return Scaffold(
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Semantics(header: true, child: const Text('Eigene Anwesenheitszeit')),
            if (!eligible) const Text('Ansicht gesperrt. Persönliche Auswahl erforderlich.')
            else ...[
              const Text('Ein bereits freigegebenes Gerät ist erforderlich. Status wird nur kurz angezeigt.'),
              if (widget.operationId == null && draft == null) ...[
                const Text('Abgeschlossenen Zeitraum in UTC (z. B. 2026-01-15T08:00:00Z) eingeben.'),
                TextField(controller: _start, enabled: !_busy,
                  decoration: const InputDecoration(labelText: 'Beginn (UTC)')),
                TextField(controller: _end, enabled: !_busy,
                  decoration: const InputDecoration(labelText: 'Ende (UTC)')),
                Wrap(spacing: 8, children: [
                  for (final kind in AttendanceKind.values)
                    Semantics(selected: _kind == kind,
                      child: OutlinedButton(
                        onPressed: _busy ? null : () => setState(() => _kind = kind),
                        child: Text(_kindLabel(kind)))),
                ]),
              ],
              if (draft != null && value == null)
                const Text('Eingabe festgehalten. Kein Nachweis einer abgeschlossenen Speicherung.'),
              if (widget.operationId == null && value == null)
                OutlinedButton(onPressed: _busy ? null : _capture,
                  child: Text(draft == null ? 'Auf diesem Gerät speichern' :
                      'Denselben Vorgang erneut speichern')),
              if (_id != null)
                OutlinedButton(onPressed: _busy ? null : _read,
                  child: const Text('Vorgang prüfen')),
              if (_busy)
                Semantics(liveRegion: true, child: const Text('Vorgang wird geprüft.')),
              if (_notice case final notice?)
                Semantics(liveRegion: true, child: Text(notice)),
              if (value != null && status != null) ...[
                Semantics(liveRegion: true, child: Text(switch (status) {
                  QueueStatus.pending => 'Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend.',
                  QueueStatus.acknowledged => 'Im Büro angekommen (bestätigte Quittung).',
                  QueueStatus.conflict => 'Klärung nötig. Ursprünglicher Vorgang bleibt erhalten.',
                })),
                if (status == QueueStatus.pending)
                  OutlinedButton(onPressed: _busy ? null : _deliver,
                    child: const Text('Vorgang übertragen')),
              ],
            ],
          ],
        ),
      ),
    );
  }
}
