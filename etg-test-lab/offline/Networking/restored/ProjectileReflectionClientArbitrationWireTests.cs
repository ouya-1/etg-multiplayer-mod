using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

// End-to-end half of the client reflection authority work.
//
// This file compiles in the same unit as tests/ProjectileReflectionTransportTests.cs
// so it can drive the real 0xC1 handshake, the real product inbound dispatch and
// the real delivery channel through that fixture's Pair/Peer/FixtureTransport.
//
// Every authenticated identity used here comes from the real handshake
// (Pair.Route, i.e. the route the product itself negotiated), never from the
// request under test. The arbitration itself is the product's own
// EtgMultiplayerPlugin.ArbitrateProjectileReflectionRequest, reached through the
// real inbound dispatch hook the transport uses.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int wireChecks, wireFailures;
        private static void WireCase(string name, Action body)
        {
            wireChecks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { wireFailures++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }

        // A host authority for one projectile, standing in for the entry the
        // native hook keeps in hostProjectileReflections. Its identity is taken
        // from the negotiated route, not invented.
        private sealed class WireAuthority
        {
            internal readonly ProjectileReflectionLease Lease;
            internal readonly ProjectileReflectionHandoff Authority;
            internal readonly ProjectileReflectionEndpoint Endpoint;
            internal readonly byte[] Invocation;
            internal readonly uint stoppedHash = 4242u;
            internal int captures;
            internal ProjectileReflectionGrant Grant;

            internal WireAuthority(ProjectileReflectionDeliveryRoute route, uint projectileId)
            {
                Lease = new ProjectileReflectionLease(route.WireSession, route.Branch,
                    route.AuthorityIncarnation, route.Floor, projectileId, 1);
                Authority = new ProjectileReflectionHandoff(Lease, route.Local);
                Endpoint = new ProjectileReflectionEndpoint(Lease, route.Local, route.Local);
                Invocation = ProjectileReflectionObservationCodec.EncodeInvocation(Lease,
                    new ProjectileReflectionInvocation {
                        NewOwner = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0,
                            route.Remote),
                        Retarget = true, MinimumSpeed = 15f, Scale = 1.5f, Damage = 2f, Spread = 3f });
            }

            internal uint Capture() { captures++; return stoppedHash; }
        }

        // Encodes the client's reflection intent exactly the way the product
        // does, from the negotiated route's remote side (the authenticated
        // client) rather than from anything in the message itself.
        private static ProjectileReflectionMessage WireRequest(WireAuthority authority,
            ProjectileReflectionDeliveryRoute route, ulong sequence)
        {
            if (authority.Invocation == null) return null;
            ProjectileReflectionRequest request = new ProjectileReflectionRequest(authority.Lease,
                route.Remote, sequence, sequence,
                ProjectileReflectionObservationCodec.Hash(authority.Invocation));
            if (!request.IsValid) return null;
            return ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, request,
                new ProjectileReflectionParticipant(), 0u, 0u, TxnState.Unknown, authority.Invocation, null);
        }

        // Installs the real arbitration as the transport's inbound authority hook
        // for this host, keyed by lease, so an arriving Request is handled by the
        // product's own inbound dispatch path.
        private sealed class WireHost
        {
            internal readonly Pair Pair;
            internal readonly Dictionary<ulong, WireAuthority> Authorities =
                new Dictionary<ulong, WireAuthority>();

            internal WireHost(Pair pair)
            {
                Pair = pair;
                EtgMultiplayerPlugin host = pair.H;
                host.In(delegate {
                    host.inboundProjectileReflectionAuthority = delegate(ReflectionTransportPeer peer,
                        ProjectileReflectionMessage message) {
                        if (message == null || message.Request == null || peer == null
                            || peer.delivery == null) return false;
                        WireAuthority authority;
                        if (!Authorities.TryGetValue(message.Request.ExpectedLease.ProjectileId, out authority))
                            return false;
                        // The authenticated source is the route's remote side as
                        // the peer itself reports it, not the message's claim.
                        ProjectileReflectionParticipant source = peer.delivery.Route.Remote;
                        if (!source.Equals(message.Request.Requester)) return false;
                        ProjectileReflectionGrant grant;
                        if (!ArbitrateProjectileReflectionRequest(authority.Authority, authority.Endpoint,
                            message.Request, source, authority.Capture, false, out grant)) return false;
                        authority.Grant = grant;
                        return true;
                    };
                });
            }

            internal WireAuthority Add(uint projectileId)
            {
                WireAuthority authority = new WireAuthority(Pair.Route, projectileId);
                Authorities[projectileId] = authority;
                return authority;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void RunClientArbitrationWireTests()
        {
            // -----------------------------------------------------------------
            // The real path: the client's Request travels the wire, the product's
            // own inbound dispatch arbitrates it against the host authority, and
            // the host ends up holding the requester's lease.
            // -----------------------------------------------------------------
            WireCase("legal-client-request-earns-a-real-grant-over-the-wire", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority authority = host.Add(61);
                ProjectileReflectionMessage request = WireRequest(authority, pair.Route, 1);
                Require(request != null, "The client did not produce a real Request message.");
                Require(pair.Queue(false, request), "The Request did not enter the client outbox.");
                pair.C.Tick(0.1f);
                pair.Pump();
                Require(authority.Grant == null,
                    "A grant appeared before the host processed anything.");
                // The host consumes its inbound queue through the real dispatch.
                pair.H.Tick(0.2f);
                ProjectileReflectionGrant grant = authority.Grant;
                Require(grant != null, "The host did not grant the client's request.");
                Require(grant.Lease.Version == authority.Lease.Version + 1
                    && grant.Lease.SameProjectile(authority.Lease),
                    "The Grant did not promote the client to the next version of the same lease.");
                Require(grant.PreviousHolder.Equals(pair.Route.Local),
                    "The Grant did not record the host as the previous holder.");
                Require(grant.ReleasedStateHash == authority.stoppedHash && authority.captures == 1,
                    "The Grant did not carry the host's own stopped state exactly once.");
                Require(grant.Request.PayloadHash == request.Request.PayloadHash,
                    "The Grant did not preserve the requester's original invocation.");
                Require(authority.Authority.Holder.Equals(pair.Route.Remote)
                    && authority.Authority.Phase == ProjectileReflectionPhase.AwaitingApplication,
                    "The authority did not hand the lease to the authenticated requester.");
            });

            // -----------------------------------------------------------------
            // Two projectiles are two host authority objects, so each has its own
            // stream and its own receiver: both start at delivery 1. (The host
            // side is what defines this, not the client's counter.)
            // -----------------------------------------------------------------
            WireCase("two-projectiles-are-two-independent-streams", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority first = host.Add(71);
                WireAuthority second = host.Add(72);
                Require(pair.Queue(false, WireRequest(first, pair.Route, 1)),
                    "The first Request did not enter the client outbox.");
                Require(pair.Queue(false, WireRequest(second, pair.Route, 1)),
                    "The second Request did not enter the client outbox.");
                pair.C.Tick(0.1f);
                pair.Pump();
                pair.H.Tick(0.2f);
                Require(first.Grant != null, "The first projectile's sequence-1 request was not admitted.");
                Require(second.Grant != null,
                    "The second projectile's own authority did not admit its sequence-1 request.");
                Require(!first.Grant.Lease.SameProjectile(second.Grant.Lease),
                    "Two projectiles were handed the same lease.");
                Require(first.Grant.Lease.ProjectileId == 71u && second.Grant.Lease.ProjectileId == 72u,
                    "A grant was issued for the wrong projectile.");
            });

            // -----------------------------------------------------------------
            // A request that skips its stream's next commit is refused, and the
            // refusal must not consume the host's stopped state.
            // -----------------------------------------------------------------
            WireCase("out-of-order-request-is-not-admitted", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority authority = host.Add(81);
                Require(pair.Queue(false, WireRequest(authority, pair.Route, 2)),
                    "The skipped Request did not enter the client outbox.");
                pair.C.Tick(0.1f);
                pair.Pump();
                pair.H.Tick(0.2f);
                Require(authority.Grant == null,
                    "A request that skipped the stream's next sequence was still admitted.");
                Require(authority.captures == 0,
                    "A refused request still consumed the host's stopped state.");
                Require(authority.Authority.Phase == ProjectileReflectionPhase.Stable,
                    "A refused request disturbed the authority phase.");
            });

            // -----------------------------------------------------------------
            // Replaying an admitted delivery must not produce a second grant or a
            // second stopped-state capture.
            // -----------------------------------------------------------------
            WireCase("duplicate-request-does-not-grant-twice", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority authority = host.Add(91);
                ProjectileReflectionMessage request = WireRequest(authority, pair.Route, 1);
                Require(pair.Queue(false, request), "The first delivery did not enter the client outbox.");
                pair.C.Tick(0.1f);
                pair.Pump();
                pair.H.Tick(0.2f);
                Require(authority.Grant != null, "The first delivery was not admitted.");
                int captures = authority.captures;
                ProjectileReflectionGrant first = authority.Grant;
                authority.Grant = null;
                Require(pair.Queue(false, request), "The replay did not enter the client outbox.");
                pair.C.Tick(0.3f);
                pair.Pump();
                pair.H.Tick(0.4f);
                Require(authority.Grant == null,
                    "A replayed delivery produced a second grant.");
                Require(authority.captures == captures,
                    "A replayed delivery captured the stopped state again.");
                Require(authority.Authority.CurrentLease.Equals(first.Lease),
                    "A replayed delivery moved the authority's lease.");
            });

            // -----------------------------------------------------------------
            // Identity is not a claim in the message. The product refuses a
            // Request whose requester is not the route's local side before it can
            // even leave the outbox, and the host independently re-checks the
            // authenticated peer on arrival. Both guards are asserted here.
            // -----------------------------------------------------------------
            WireCase("a-forged-requester-cannot-leave-the-outbox", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority authority = host.Add(101);
                ProjectileReflectionParticipant forged = new ProjectileReflectionParticipant(2,
                    pair.Route.Remote.Incarnation, pair.Route.Remote.ConnectionGeneration);
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(authority.Lease,
                    forged, 1, 1, ProjectileReflectionObservationCodec.Hash(authority.Invocation));
                Require(request.IsValid, "The forged request was not even well formed.");
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, request, new ProjectileReflectionParticipant(),
                    0u, 0u, TxnState.Unknown, authority.Invocation, null);
                Require(message != null, "The forged request was not encodable.");
                Require(!pair.Queue(false, message),
                    "A request claiming someone else's identity was accepted into the outbox.");
                Require(authority.Grant == null, "A forged requester was granted the lease.");
                Require(authority.captures == 0,
                    "A forged requester consumed the host's stopped state.");
                // The host's own guard, exercised directly: an arriving message
                // whose requester does not match the authenticated peer is
                // refused even if it somehow reached the wire.
                ProjectileReflectionGrant hostGrant = null;
                bool arbitrated = pair.H.In(delegate {
                    return ArbitrateProjectileReflectionRequest(authority.Authority, authority.Endpoint,
                        request, pair.Route.Remote, authority.Capture, false, out hostGrant);
                });
                Require(!arbitrated,
                    "The host arbitrated a request whose requester did not match the route.");
                Require(hostGrant == null, "The host produced a grant for a mismatched requester.");
                Require(authority.captures == 0,
                    "The host consumed stopped state for a mismatched requester.");
                Require(authority.Authority.Phase == ProjectileReflectionPhase.Stable,
                    "A mismatched requester disturbed the authority phase.");
            });

            // -----------------------------------------------------------------
            // Arriving in the inbox is storage, not authority. Until the host
            // processes it, nothing may have changed.
            // -----------------------------------------------------------------
            WireCase("delivery-ack-is-not-a-grant", delegate {
                Pair pair = new Pair();
                pair.Start();
                WireHost host = new WireHost(pair);
                WireAuthority authority = host.Add(111);
                Require(pair.Queue(false, WireRequest(authority, pair.Route, 1)),
                    "The Request did not enter the client outbox.");
                pair.C.Tick(0.1f);
                pair.Pump();
                Require(authority.Grant == null, "A grant appeared before the host ran.");
                Require(authority.Authority.Phase == ProjectileReflectionPhase.Stable
                    && authority.Authority.Holder.Equals(pair.Route.Local),
                    "Arriving in the inbox already changed the authority.");
                Require(authority.captures == 0,
                    "Storage of the Request captured the host's stopped state.");
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunClientArbitrationWireSuite()
        {
            RunClientArbitrationWireTests();
            Console.WriteLine("REFLECTION_CLIENT_ARBITRATION_WIRE_CHECKS=" + wireChecks
                + " FAIL=" + wireFailures);
            return wireFailures == 0 ? 0 : 1;
        }
    }

    public static class ReflectionClientArbitrationWireTestEntry
    {
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
                if (args == null || args.Length < 1) return null;
                string path = System.IO.Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
                return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayer.EtgMultiplayerPlugin.RunClientArbitrationWireSuite();
        }
    }
}
