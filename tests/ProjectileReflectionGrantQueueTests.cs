using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void DestroyUnsettledHostReflection(Projectile projectile)
        {
#if H3_COMBAT
            if (Instance.hostProjectileReflections.ContainsKey(projectile))
                throw new InvalidOperationException("Retirement destroyed before removing reflection entry");
            projectile.gameObject.activeInHierarchy = false;
            Instance.RetireHostProjectileReflection(projectile, false);
#endif
        }
        private sealed class QueueAssertion : Exception { public QueueAssertion(string message) : base(message) { } }
        private static int cases, failures, errors;
        private static void Require(bool condition, string message) { if (!condition) throw new QueueAssertion(message); }
        private static void Setup(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (QueueAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; }
        }
        private sealed class QueuePair
        {
            internal readonly EtgMultiplayerPlugin host;
            internal readonly ReflectionTransportPeer peer;
            internal readonly ProjectileReflectionMessageDelivery client;
            internal readonly Projectile projectile;
            internal readonly HostProjectileReflection entry;
            internal readonly ProjectileReflectionRequest request;
            internal readonly ProjectileReflectionMessage requestMessage;
            internal readonly ProjectileReflectionEndpoint endpoint;
            internal readonly List<ProjectileReflectionMessage> received = new List<ProjectileReflectionMessage>();
            internal ProjectileReflectionMessage applied;
            internal int bodies;
            internal float clock = 10;

            internal QueuePair(bool full = true)
            {
                Time.unscaledTime = clock;
                GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
                host = new EtgMultiplayerPlugin(); Instance = host;
                Setup(host.EnsureProjectileReflectionTransport(), "host scope");
                Peer connection = new Peer { handle = new PeerHandle { id = 100 }, assignedSlot = 1,
                    participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid(), originBinding = 21, connectionGeneration = 1 };
                host.peers.Add(connection.handle, connection);
                peer = host.GetReflectionTransportPeer(connection.handle);
                Setup(peer != null, "actual peer admission");
                peer.delivery = new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
                    host.wireSessionId, host.branch, host.incarnation, 1, Guid.NewGuid(),
                    new ProjectileReflectionParticipant(0, host.incarnation, host.binding),
                    new ProjectileReflectionParticipant(1, connection.incarnationId, connection.originBinding)));
                peer.ready = true;
                client = new ProjectileReflectionMessageDelivery(peer.delivery.Route.Reverse());
                host.BindProjectileReflectionInboundHandlers();
                AIActor enemy = new AIActor();
                host.enemyStates.Add(42, new EnemyState { actor = enemy, floor = 1 });
                projectile = new Projectile { Owner = enemy, Shooter = enemy.specRigidbody };
                host.hostProjectiles.Add(1, new NetworkProjectile { projectile = projectile });
                host.hostProjectileIds.Add(projectile, 1);
                entry = host.EnsureHostProjectileReflection(projectile);
                Setup(entry != null, "actual host reflection entry");
                ProjectileReflectionLease lease = entry.authority.CurrentLease;
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(lease,
                    new ProjectileReflectionInvocation { NewOwner = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, peer.delivery.Route.Remote),
                        Retarget = true, MinimumSpeed = 10, Scale = 1.5f, Damage = 2, Spread = 3 });
                request = new ProjectileReflectionRequest(lease, peer.delivery.Route.Remote, 1, 1,
                    ProjectileReflectionObservationCodec.Hash(invocation));
                requestMessage = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request,
                    request, default(ProjectileReflectionParticipant), 0, 0, TxnState.Unknown, invocation, null);
                endpoint = new ProjectileReflectionEndpoint(lease, entry.local, peer.delivery.Route.Remote);
                Setup(endpoint.Expect(request), "client expectation");
                if (full)
                {
                    for (ulong nonce = 1; nonce <= ProjectileReflectionDeliveryChannel.Window; nonce++)
                    {
                        ProjectileReflectionMessage query = ProjectileReflectionMessageCodec.CreateLeaseQuery((uint)(100 + nonce), nonce);
                        ProjectileReflectionMessage reply = ProjectileReflectionMessageCodec.CreateLeaseReply(query.Lookup,
                            ProjectileReflectionLeaseStatus.Unavailable, default(ProjectileReflectionLease), default(ProjectileReflectionParticipant));
                        ulong sequence;
                        Setup(peer.delivery.TryEnqueue(reply, out sequence), "fill actual reliable outbox");
                    }
                    ulong rejected;
                    Setup(peer.delivery.OutboxCount == 16 && !peer.delivery.TryEnqueue(
                        ProjectileReflectionMessageCodec.CreateLeaseReply(
                            ProjectileReflectionMessageCodec.CreateLeaseQuery(200, 20).Lookup,
                            ProjectileReflectionLeaseStatus.Unavailable, default(ProjectileReflectionLease), default(ProjectileReflectionParticipant)),
                        out rejected), "actual 16-item saturation");
                }
            }

            internal void Send(ProjectileReflectionMessage message, bool deliver = true)
            {
                Instance = host;
                ulong sequence;
                Setup(client.TryEnqueue(message, out sequence), "client enqueue");
                client.Flush(clock, delegate(byte[] packet) {
                    host.currentEnvelopeBinding = peer.binding;
                    host.HandleProjectileReflectionTransport(ProjectileReflectionTransportWire.WrapDelivery(packet), peer.handle);
                    return true;
                }, 16);
                if (deliver) Pump();
            }

            internal void Tick(bool deliver = true)
            {
                Instance = host; Time.unscaledTime = clock += .05f;
                host.TickProjectileReflectionTransport();
                if (deliver) Pump();
            }

            internal void Pump()
            {
                while (host.sentPackets.Count > 0)
                {
                    byte[] packet = host.sentPackets.Dequeue();
                    ProjectileReflectionTransportWire.Frame frame;
                    Setup(ProjectileReflectionTransportWire.TryRead(packet, out frame)
                        && frame.Kind == ProjectileReflectionTransportWire.Delivery, "actual wrapped delivery");
                    byte[] ack;
                    Setup(client.Receive(frame.Packet, peer.delivery.Route.Local, out ack), "client storage receive");
                    if (ack != null)
                    {
                        host.currentEnvelopeBinding = peer.binding;
                        host.HandleProjectileReflectionTransport(ProjectileReflectionTransportWire.WrapDelivery(ack), peer.handle);
                    }
                }
                ulong sequence;
                ProjectileReflectionMessage message;
                while (client.TryPeek(out sequence, out message))
                {
                    received.Add(message);
                    Setup(client.Consume(sequence), "client business consume");
                }
            }

            internal void Request(bool deliver = true)
            {
                Send(requestMessage); Tick(deliver);
                Setup(entry.authority.Phase == ProjectileReflectionPhase.AwaitingApplication
                    && entry.authority.CurrentLease.Version == 2 && projectile.suspensions == 1
                    && !entry.endpoint.CanSimulate && !projectile.enabled && !projectile.specRigidbody.enabled,
                    "request did not actually release once");
            }

            internal ProjectileReflectionMessage Recover()
            {
                for (int step = 0; step < 5; step++) Tick();
                ProjectileReflectionMessage found = Find(ProjectileReflectionMessageKind.Grant);
                Require(found != null, "grant missing after capacity recovery");
                Require(found.Request.SameDelivery(request) && found.Grant().Lease.Version == 2
                    && entry.authority.CurrentLease.Version == 2 && projectile.suspensions == 1,
                    "recovery released or promoted again");
                ProjectileReflectionInvocation invocation;
                Require(ProjectileReflectionObservationCodec.TryReadInvocation(found.Invocation,
                    request.ExpectedLease, out invocation) && invocation.Retarget && invocation.MinimumSpeed == 10
                    && invocation.Scale == 1.5f && invocation.Damage == 2 && invocation.Spread == 3,
                    "recovery changed original invocation");
                return found;
            }

            internal ProjectileReflectionMessage Find(ProjectileReflectionMessageKind kind)
            {
                foreach (ProjectileReflectionMessage message in received) if (message.Kind == kind) return message;
                return null;
            }

            internal void Complete(ProjectileReflectionMessage grantMessage)
            {
                ProjectileReflectionGrant grant = grantMessage.Grant();
                byte[] postState = null;
                byte outcome = endpoint.Execute(grant, delegate {
                    bodies++;
                    ProjectileReflectionObservation observation;
                    ProjectileReflectionAgunimState agunim;
                    Setup(ProjectileReflectionStateCodec.TryRead(grantMessage.StateBytes, request.ExpectedLease,
                        out observation, out agunim), "released state decode");
                    observation.Owner = observation.Shooter = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, peer.delivery.Route.Remote);
                    observation.Damage = 90; observation.Speed = 25;
                    observation.DirectionX = -1; observation.DirectionY = 0;
                    observation.VelocityX = observation.LastVelocityX = -25;
                    observation.VelocityY = observation.LastVelocityY = 0;
                    observation.PlayerCollision = false; observation.EnemyCollision = true;
                    postState = ProjectileReflectionStateCodec.Encode(grant.Lease, observation, agunim);
                    return ProjectileReflectionObservationCodec.Hash(postState);
                });
                Setup(outcome == TxnState.Executed && endpoint.HandBackAuthority(grant), "modeled client execution");
                applied = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Applied, request,
                    grant.PreviousHolder, grant.ReleasedStateHash, endpoint.ExecutionResultHash, outcome,
                    grantMessage.Invocation, postState);
                Send(applied); Tick();
                ProjectileReflectionMessage result = Find(ProjectileReflectionMessageKind.Result);
                Require(result != null && result.Request.SameDelivery(request) && result.State == TxnState.Executed,
                    "one round did not complete Applied and Result");
                Require(bodies == 1 && entry.adopted.Count == 1 && host.hostReflectionGrantsSent == 1
                    && entry.endpoint.CanSimulate && entry.authority.Phase == ProjectileReflectionPhase.Stable
                    && entry.authority.Holder.Equals(entry.local) && projectile.enabled && projectile.specRigidbody.enabled
                    && projectile.baseData.damage == 90, "one round did not resume exactly once");
            }
        }

        public static int Main()
        {
            Case("queue-full-tick-recovery", delegate {
                QueuePair pair = new QueuePair(); pair.Request(); pair.Complete(pair.Recover());
            });
            Case("duplicate-full-request", delegate {
                QueuePair pair = new QueuePair(); pair.Request(false);
                long duplicates = pair.host.hostReflectionRequestDuplicate;
                pair.Send(pair.requestMessage, false); pair.Tick(false);
                Setup(pair.peer.delivery.OutboxCount == 16, "duplicate did not reach saturated outbox");
                Require(pair.host.hostReflectionRequestDuplicate == duplicates + 1,
                    "in-flight request was not recognized before stale lease check");
                pair.Pump(); pair.Complete(pair.Recover());
            });
            Case("duplicate-recovery-no-promote", delegate {
                QueuePair pair = new QueuePair(); pair.Request(); pair.Send(pair.requestMessage); pair.Tick();
                pair.Complete(pair.Recover());
                pair.Send(pair.requestMessage); pair.Tick();
                Require(pair.entry.authority.CurrentLease.Version == 2 && pair.projectile.suspensions == 1
                    && pair.host.hostReflectionGrantsSent == 1 && pair.bodies == 1,
                    "completed duplicate earned another grant");
            });
            Case("reliable-grant-retry", delegate {
                QueuePair pair = new QueuePair(); pair.Request();
                pair.Tick(); pair.Tick(false);
                int withheld = pair.host.sentPackets.Count;
                pair.host.sentPackets.Clear();
                Require(withheld > 0, "recovered grant was never sent");
                pair.clock += .3f; pair.Tick();
                ProjectileReflectionMessage grant = pair.Find(ProjectileReflectionMessageKind.Grant);
                Require(grant != null, "reliable retry lost recovered grant");
                pair.Complete(grant);
            });
            Case("ordinary-one-round", delegate {
                QueuePair pair = new QueuePair(false); pair.Request();
                pair.Complete(pair.Find(ProjectileReflectionMessageKind.Grant));
                pair.Send(pair.applied); pair.Tick();
                Require(pair.bodies == 1 && pair.entry.adopted.Count == 1 && pair.host.hostReflectionResultsSent == 2,
                    "Applied retry changed execution or adoption");
            });
            Case("retired-no-old-grant", delegate {
                QueuePair pair = new QueuePair(); pair.Request();
                pair.host.RetireHostProjectileReflection(pair.projectile);
                for (int step = 0; step < 5; step++) pair.Tick();
                Require(pair.Find(ProjectileReflectionMessageKind.Grant) == null && pair.bodies == 0
                    && pair.entry.authority.Phase == ProjectileReflectionPhase.Retired, "retired grant was retried");
#if H3_COMBAT
                Require(!pair.projectile.gameObject.activeInHierarchy, "H3 unsettled reflection survived retirement");
#endif
            });
#if H3_COMBAT
            Case("H3-retirement-preserves-pooled-stable", delegate {
                QueuePair stable = new QueuePair(false);
                stable.host.RetireHostProjectileReflection(stable.projectile);
                Require(stable.projectile.gameObject.activeInHierarchy, "Stable projectile destroyed");
                QueuePair pooled = new QueuePair(); pooled.Request();
                pooled.host.RetireHostProjectileReflection(pooled.projectile, false);
                Require(pooled.projectile.gameObject.activeInHierarchy, "Pooled projectile destroyed");
                QueuePair stale = new QueuePair(); stale.Request();
                stale.host.hostProjectileIds[stale.projectile] = 2;
                stale.host.RetireHostProjectileReflection(stale.projectile);
                Require(stale.projectile.gameObject.activeInHierarchy, "New projectile incarnation destroyed");
            });
#endif
            Case("floor-change-no-old-grant", delegate {
                QueuePair pair = new QueuePair(); pair.Request(); pair.host.hostFloorCounter++;
                for (int step = 0; step < 5; step++) pair.Tick();
                Require(pair.Find(ProjectileReflectionMessageKind.Grant) == null && pair.bodies == 0,
                    "old floor grant was retried");
            });
            Case("clear-no-old-grant", delegate {
                QueuePair pair = new QueuePair(); pair.Request(); pair.host.ClearHostProjectileReflections();
                for (int step = 0; step < 5; step++) pair.Tick();
                Require(pair.Find(ProjectileReflectionMessageKind.Grant) == null && pair.bodies == 0
                    && pair.entry.authority.Phase == ProjectileReflectionPhase.Retired, "cleared grant was retried");
            });
            Case("new-channel-no-old-grant", delegate {
                QueuePair pair = new QueuePair(); pair.Request();
                ProjectileReflectionDeliveryRoute route = pair.peer.delivery.Route;
                pair.peer.delivery.Close();
                pair.peer.delivery = new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
                    route.WireSession, route.Branch, route.AuthorityIncarnation, route.Floor, Guid.NewGuid(), route.Local, route.Remote));
                for (int step = 0; step < 5; step++) pair.Tick(false);
                Require(pair.host.hostReflectionGrantsSent == 0 && pair.peer.delivery.OutboxCount == 0,
                    "old channel grant was retried");
            });
            Console.WriteLine("REFLECTION_GRANT_QUEUE cases=" + cases + " failures=" + failures + " errors=" + errors + " native=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
