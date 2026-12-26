// Test-only protocol specification. All identities, UUIDs, keys and witnesses
// are distinct symbolic integers. Times are synthetic UTC microseconds.
// No app imports, I/O, grant, credential, signature or queue are possible.
typedef Scope = ({
  int origin,
  int tenant,
  int company,
  int account,
  int membership,
  int issuer,
});

typedef Selection = ({
  Scope scope,
  int owner,
  int generation,
  int selection,
  int firstPage,
  int? after,
  int cancel,
});

typedef Intent = ({
  Selection selection,
  int candidate,
  int request,
  int expectedRevision,
});

typedef Material = ({int key, int witness});

typedef Head = ({
  int device,
  int revision,
  int issued,
  int expires,
  int observed,
  bool active,
});

typedef Receipt = ({Scope scope, int request, Head head});

typedef Binding = ({
  Scope scope,
  int request,
  int device,
  int revision,
  int issued,
  int expires,
  Material material,
  int remaining,
});

enum Step {
  firstPage,
  explicitPreparation,
  explicitConfirmation,
  emptyLocalSlot,
  markerWriteStarted,
  markerDurable,
  continuityStarted,
  continuityReturned,
  nativeStarted,
  nativeReturned,
  proofChecked,
  dispatchRecorded,
  sent,
  replyLost,
  explicitReconciliation,
  exactDirectoryHead,
  existingProofChecked,
  replaySent,
  receipt,
  witnessRechecked,
  beforeCommit,
  commitAcknowledged,
  readBack,
  ownerRechecked,
}

// Each event is a claim made by the test, never a capability.
// The same intent and cancellation must survive every asynchronous boundary.
final class Observation {
  const Observation(
    this.step,
    this.intent, {
    this.current = true,
    this.witness,
    this.material,
    this.directoryScope,
    this.head,
    this.receipt,
    this.binding,
    this.elapsed = 0,
    this.stableClock = true,
  });
  final Step step;
  final Intent intent;
  final bool current;
  final int? witness;
  final Material? material;
  final Scope? directoryScope;
  final Head? head;
  final Receipt? receipt;
  final Binding? binding;
  // Conservative elapsed time since sending, including the final local checks.
  final int elapsed;
  final bool stableClock;
}

enum Review {
  stoppedBeforeEffects,
  preserveUnconfirmed,
  keepBindingClosed,
  completeEvidence,
}

const _maxInterval = Duration(hours: 720);

bool _active(Head head, Intent intent, int floor) =>
    head.device == intent.candidate &&
    head.revision == 1 &&
    head.active &&
    head.issued >= floor &&
    head.observed >= head.issued &&
    head.expires > head.observed &&
    head.expires - head.issued <= _maxInterval.inMicroseconds;

final class _Stop implements Exception {
  const _Stop();
}

// Pure trace check. A complete trace still needs the real trusted core.
// Missing, out-of-order, stale or repeated evidence stops the check.
Review review(
  Intent intent,
  int serverAtPreparation,
  List<Observation> history, {
  bool alreadyPrepared = false,
}) {
  var position = 0;
  var stopped = Review.stoppedBeforeEffects;
  var sent = false;
  var elapsed = 0;
  var available = _maxInterval.inMicroseconds;

  void require(bool condition) {
    if (!condition) throw const _Stop();
  }

  Observation take(Step expected, {Material? pinned}) {
    require(position < history.length);
    final event = history[position++];
    require(event.step == expected && event.current && event.intent == intent);
    if (pinned != null) require(event.material == pinned);
    if (expected == Step.sent) sent = true;
    if (sent) {
      // A later valid clock sample must not erase an earlier discontinuity.
      require(
        event.stableClock &&
            event.elapsed >= elapsed &&
            event.elapsed < available,
      );
      elapsed = event.elapsed;
    }
    return event;
  }

  try {
    require(
      !alreadyPrepared &&
          intent.selection.after == null &&
          intent.selection.firstPage > 0 &&
          intent.expectedRevision == 0 &&
          intent.candidate > 0 &&
          intent.request > 0 &&
          intent.candidate != intent.request,
    );
    take(Step.firstPage);
    take(Step.explicitPreparation);
    take(Step.explicitConfirmation);
    take(Step.emptyLocalSlot);
    take(Step.markerWriteStarted);
    // Even an interrupted first persistent write may have taken effect.
    stopped = Review.preserveUnconfirmed;
    take(Step.markerDurable);
    take(Step.continuityStarted);
    final witness = take(Step.continuityReturned).witness;
    require(
      witness != null &&
          witness > 0 &&
          take(Step.nativeStarted).witness == witness,
    );
    final material = take(Step.nativeReturned).material;
    if (material == null || material.key <= 0 || material.witness != witness) {
      throw const _Stop();
    }
    take(Step.proofChecked, pinned: material);
    take(Step.dispatchRecorded, pinned: material);
    take(Step.sent, pinned: material);

    Head? seen;
    if (position < history.length && history[position].step == Step.replyLost) {
      take(Step.replyLost);
      take(Step.explicitReconciliation);
      // Server POST is issue-or-replay. Do not model a second send if
      // there is no current exact revision to constrain it to a replay.
      final directory = take(Step.exactDirectoryHead);
      require(directory.directoryScope == intent.selection.scope);
      seen = directory.head;
      if (seen == null || !_active(seen, intent, serverAtPreparation)) {
        throw const _Stop();
      }
      available = seen.expires - seen.observed;
      require(elapsed < available);
      take(Step.existingProofChecked, pinned: material);
      take(Step.replaySent, pinned: material);
    }

    final answer = take(Step.receipt);
    final receipt = answer.receipt;
    if (receipt == null) throw const _Stop();
    final head = receipt.head;
    require(
      receipt.scope == intent.selection.scope &&
          receipt.request == intent.request &&
          _active(head, intent, serverAtPreparation),
    );
    if (seen != null) {
      require(
        head.issued == seen.issued &&
            head.expires == seen.expires &&
            head.observed >= seen.observed,
      );
    }

    available = head.expires - head.observed;
    require(elapsed < available);
    take(Step.witnessRechecked, pinned: material);
    final commit = take(Step.beforeCommit, pinned: material);
    final binding = (
      scope: receipt.scope,
      request: receipt.request,
      device: head.device,
      revision: head.revision,
      issued: head.issued,
      expires: head.expires,
      material: material,
      remaining: available - elapsed,
    );
    require(commit.binding == binding);
    // An interrupted COMMIT may be durable. Reopening must not publish it.
    stopped = Review.keepBindingClosed;
    take(Step.commitAcknowledged);
    final read = take(Step.readBack, pinned: material);
    require(read.binding == binding);
    take(Step.ownerRechecked, pinned: material);
    require(position == history.length);
    return Review.completeEvidence;
  } on _Stop {
    return stopped;
  }
}
