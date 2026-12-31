// The prepared draft already presents a scoped warning for this outcome.
export const unconfirmedDraft = Symbol();

// Host-memory lifetime only. Keep no form values, credentials or previous responses.
export class DraftAttempts {
  private actor?: string;
  private tenant?: string;
  private readonly pending = new Map<string, symbol>();

  clear() {
    this.actor = this.tenant = undefined;
    this.pending.clear();
  }

  // Called only by TenantPage after successful current identity and tenant reads.
  identify(actor: string) {
    if (actor !== this.actor) this.clear();
    this.actor = actor;
  }

  select(actor: string, tenant: string) {
    if (actor !== this.actor) return;
    if (tenant !== this.tenant) this.pending.clear();
    this.tenant = tenant;
  }

  forQuote(actor: string, tenant: string, company: string, quote: string, revision: number) {
    const key = [company, quote, revision].join('/');
    const current = () => this.actor === actor && this.tenant === tenant;
    return {
      current,
      unresolved: () => current() && this.pending.has(key),
      sent: () => {
        if (!current()) throw 409;
        const attempt = Symbol();
        this.pending.set(key, attempt);
        return () => {
          if (!current() || this.pending.get(key) !== attempt) throw 409;
          this.pending.delete(key);
        };
      },
    };
  }
}
