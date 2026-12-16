import { expect, test } from 'vitest';
import { Vector3 } from 'three';
import { HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
test('loads the planning primitives', () => expect(new Vector3(3, 4, 0).length()).toBe(5));
test('builds a disconnected SignalR client', () => expect(new HubConnectionBuilder().withUrl('http://127.0.0.1:49152/events').build().state).toBe(HubConnectionState.Disconnected));
