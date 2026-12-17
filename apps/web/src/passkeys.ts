import type { ProtectedApi } from './SignInPanel';

type Challenge<T> = { state: string; options: T };

export class PasskeyError extends Error {}

export function supportsPasskeys() {
  return typeof PublicKeyCredential !== 'undefined' && window.isSecureContext &&
    (window.location.hostname === 'localhost' || window.location.protocol === 'https:') &&
    typeof PublicKeyCredential.parseCreationOptionsFromJSON === 'function' &&
    typeof PublicKeyCredential.parseRequestOptionsFromJSON === 'function' &&
    typeof PublicKeyCredential.prototype.toJSON === 'function';
}

async function ceremony(action: () => Promise<Credential | null>) {
  try {
    const credential = await action();
    if (credential instanceof PublicKeyCredential) return credential.toJSON();
  } catch {
    // Browser errors can contain authenticator details. Only show a neutral, actionable message.
  }
  throw new PasskeyError('Passkey nicht bestätigt. Bitte prüfen Sie das Gerät und versuchen Sie es erneut.');
}

export async function registerPasskey(api: ProtectedApi) {
  const { options, state } = await api<Challenge<PublicKeyCredentialCreationOptionsJSON>>('/factors/passkeys/start', 'POST');
  const credential = await ceremony(() => navigator.credentials.create({
    publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options)
  }));
  return { credential, state };
}

export async function provePasskey(api: ProtectedApi) {
  const { options, state } = await api<Challenge<PublicKeyCredentialRequestOptionsJSON>>('/auth/passkeys/start', 'POST');
  const credential = await ceremony(() => navigator.credentials.get({
    publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options)
  }));
  return { credential, state };
}
