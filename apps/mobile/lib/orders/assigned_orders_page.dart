import 'dart:async';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:material_ui/material_ui.dart';

/// Online-only view. The containing app owns personal login and scope
/// transitions; the displayed labels are only observations from the read.
class AssignedOrdersPage extends StatefulWidget {
  const AssignedOrdersPage({required this.session, super.key});
  final AssignedOrderSession? session;

  @override
  State<AssignedOrdersPage> createState() => _AssignedOrdersPageState();
}

class _AssignedOrdersPageState extends State<AssignedOrdersPage>
    with WidgetsBindingObserver {
  bool _foreground = true;
  StreamSubscription<void>? _sessionSubscription;
  OrderRequest? _request;
  AssignedOrderPage? _page;
  AssignedOrderVisit? _visit;
  bool _loadingDetail = false;
  OrderFailure? _failure;
  int _pageNumber = 1;
  int _generation = 0;

  @override
  void initState() {
    super.initState();
    final binding = WidgetsBinding.instance;
    binding.addObserver(this);
    final state = binding.lifecycleState;
    _foreground = state == null || state == AppLifecycleState.resumed;
    _observeSession(widget.session);
    _loadList();
  }

  @override
  void didUpdateWidget(covariant AssignedOrdersPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.session, widget.session)) {
      _discard();
      _observeSession(widget.session);
      _loadList();
    }
  }

  void _observeSession(AssignedOrderSession? session) {
    final prior = _sessionSubscription;
    _sessionSubscription = null;
    if (prior != null) unawaited(prior.cancel());
    if (session == null || !session.isValid) return;
    _sessionSubscription = session.invalidations.listen((_) {
      if (mounted && identical(widget.session, session)) {
        // Includes external invalidation and late 401 from any request of
        // this exact personal session, even while the view is backgrounded.
        setState(_discard);
      }
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final active = state == AppLifecycleState.resumed;
    if (active == _foreground) return;
    setState(() {
      _foreground = active;
      _discard();
    });
    if (active) _loadList();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _observeSession(null);
    _discard();
    super.dispose();
  }

  void _discard() {
    _generation++;
    _request?.cancel();
    _request = null;
    _page = null;
    _visit = null;
    _loadingDetail = false;
    _failure = null;
    _pageNumber = 1;
  }

  bool _current(AssignedOrderSession session, OrderRequest request) =>
      mounted &&
      _foreground &&
      session.isValid &&
      identical(widget.session, session) &&
      identical(_request, request) &&
      !request.isCancelled;

  Future<void> _read<T>(
    Uri Function(AssignedOrderSession) path,
    T Function(OrderHttpReply) parse,
    void Function(T) accept, {
    bool loadingDetail = false,
  }) async {
    final session = widget.session;
    if (!_foreground || session == null || !session.isValid) return;
    final request = OrderRequest();
    setState(() {
      _discard();
      _request = request;
      _loadingDetail = loadingDetail;
    });
    try {
      // Observe authentication failures on the captured session BEFORE
      // applying UI-generation or timeout guards. Future.timeout consumes
      // late source success/errors, but this preceding observer still runs.
      final response = session.transport
          .get(path(session), request)
          .then(
            (reply) {
              if (reply.status == 401) session.invalidate();
              return reply;
            },
            onError: (Object error, StackTrace stack) {
              _invalidateIfUnauthorized(session, error);
              Error.throwWithStackTrace(error, stack);
            },
          );
      final reply = await response.timeout(const Duration(seconds: 15));
      if (!_current(session, request)) return;
      final data = parse(reply);
      if (!_current(session, request)) return;
      setState(() {
        _request = null;
        _loadingDetail = false;
        accept(data);
      });
    } catch (error) {
      _invalidateIfUnauthorized(session, error);
      if (!_current(session, request)) return;
      final failure = error is OrderReadException
          ? error.failure
          : OrderFailure.unavailable;
      setState(() {
        _discard();
        _failure = failure;
      });
    }
  }

  void _invalidateIfUnauthorized(AssignedOrderSession captured, Object error) {
    if (error is OrderReadException &&
        error.failure == OrderFailure.unauthorized) {
      captured.invalidate();
    }
  }

  void _loadList({String? after, int pageNumber = 1}) {
    unawaited(
      _read(
        (session) => session.list(after: after),
        (reply) => AssignedOrderPage.fromReply(reply, after: after),
        (page) {
          _page = page;
          _pageNumber = pageNumber;
        },
      ),
    );
  }

  void _loadDetail(AssignedOrder selected) {
    unawaited(
      _read(
        (session) => session.visit(selected.assignmentId),
        (reply) => AssignedOrderVisit.fromReply(reply, selected),
        (visit) => _visit = visit,
        loadingDetail: true,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    // A retained button from a previous page or login must never send
    // its assignment or cursor through the newly selected session.
    final generation = _generation;
    VoidCallback current(VoidCallback action) => () {
      if (mounted && _foreground && generation == _generation) action();
    };

    final widgets = <Widget>[
      Semantics(
        header: true,
        child: Text(
          'Meine Aufträge',
          style: Theme.of(context).textTheme.headlineSmall,
        ),
      ),
      const SizedBox(height: CraftDesign.space4),
    ];
    void message(String text) =>
        widgets.add(Semantics(liveRegion: true, child: Text(text)));
    if (!_foreground || widget.session == null) {
      message('Persönliche Online-Sitzung erforderlich.');
    } else if (!widget.session!.isValid) {
      message('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.');
    } else if (_request != null) {
      message('Aufträge werden geladen.');
      if (_loadingDetail) {
        widgets.add(
          OutlinedButton(
            onPressed: current(_loadList),
            child: const Text('Zur Auftragsliste'),
          ),
        );
      }
    } else if (_failure case final failure?) {
      message(switch (failure) {
        OrderFailure.unauthorized =>
          'Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.',
        OrderFailure.forbidden => 'Kein Zugriff auf diese Auswahl.',
        OrderFailure.notFound => 'Zuordnung oder Seite nicht mehr verfügbar.',
        OrderFailure.unavailable => 'Online-Abruf fehlgeschlagen.',
        OrderFailure.invalid => 'Antwort konnte nicht sicher gelesen werden.',
      });
      widgets.add(const SizedBox(height: CraftDesign.space4));
      widgets.add(
        OutlinedButton(
          onPressed: current(_loadList),
          child: const Text('Liste neu laden'),
        ),
      );
    } else if (_visit case final visit?) {
      final labels = visit.labels;
      final detail = labels.detail;
      widgets.add(
        Semantics(
          header: true,
          child: Text(
            'Auftrag ${detail.assignment.orderNumber}',
            style: Theme.of(context).textTheme.titleLarge,
          ),
        ),
      );
      widgets.addAll([
        const Text('Online-Stand beim Laden, keine Offline-Freigabe.'),
        Semantics(
          label: visit.startLabel,
          excludeSemantics: true,
          child: Text(
            visit.startLabel,
            style: Theme.of(context).textTheme.titleMedium,
          ),
        ),
        Semantics(
          label: 'Kunde: ${labels.customer.name}',
          excludeSemantics: true,
          child: Text('Kunde: ${labels.customer.name}'),
        ),
        Semantics(
          label: 'Baustelle: ${labels.site.name}',
          excludeSemantics: true,
          child: Text('Baustelle: ${labels.site.name}'),
        ),
        Text('Zuordnungsstand: ${detail.assignment.assignmentRevision}'),
        Text('Projektstand: ${detail.projectRevision}'),
        Text('Besetzungsstand: ${detail.allocationRevision}'),
        const SizedBox(height: CraftDesign.space2),
        // The same order may have other assignments beyond this page.
        const Text(
          'Bitte Beginn, Kunde und Baustelle prüfen. Bei gleichem Beginn '
          'oder unklarem Termin bitte die Disposition fragen.',
        ),
        const SizedBox(height: CraftDesign.space4),
        OutlinedButton(
          onPressed: current(_loadList),
          child: const Text('Zur Auftragsliste'),
        ),
      ]);
    } else if (_page case final page?) {
      message('Seite $_pageNumber');
      if (page.items.isEmpty) {
        message('Keine zugewiesenen Aufträge.');
      }
      final numbers = page.items.map((item) => item.orderNumber).toSet();
      if (numbers.length < page.items.length) {
        message(
          'Mehrere Zuordnungen zur selben Auftragsnummer. '
          'Die Reihenfolge sagt nichts über die Besuchszeit aus.',
        );
      }
      for (final (index, item) in page.items.indexed) {
        widgets.add(const SizedBox(height: CraftDesign.space2));
        widgets.add(
          OutlinedButton(
            onPressed: current(() => _loadDetail(item)),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('Auftrag ${item.orderNumber}'),
                Text('Zeile ${index + 1} · Stand ${item.assignmentRevision}'),
              ],
            ),
          ),
        );
      }
      widgets.add(const SizedBox(height: CraftDesign.space4));
      if (page.next case final next?) {
        widgets.add(
          OutlinedButton(
            onPressed: current(
              () => _loadList(after: next, pageNumber: _pageNumber + 1),
            ),
            child: const Text('Nächste Seite'),
          ),
        );
      }
      widgets.add(
        OutlinedButton(
          onPressed: current(_loadList),
          child: const Text('Liste neu laden'),
        ),
      );
    } else {
      widgets.add(
        OutlinedButton(
          onPressed: current(_loadList),
          child: const Text('Liste neu laden'),
        ),
      );
    }

    return Scaffold(
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          children: widgets,
        ),
      ),
    );
  }
}
