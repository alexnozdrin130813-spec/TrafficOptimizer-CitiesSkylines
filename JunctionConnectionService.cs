using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework;
using TrafficOptimizer.Core;
using TrafficOptimizer.Patches;
using UnityEngine;

namespace TrafficOptimizer.Services
{
    public sealed class JunctionConnectionService : ServiceBase
    {
        private const int DebounceFrames = 240;
        private const int PeriodicCheckFrames = 7200;
        private const int PeriodicNodeBatchSize = 128;
        private const int MaximumConnectionsPerNode = 2048;
        private static JunctionConnectionService _instance;
        private static int _cityGeneration;
        private static int _serviceGeneration;

        private readonly Dictionary<ushort, List<Connection>> _ownedConnections =
            new Dictionary<ushort, List<Connection>>();
        private NodeSignature[] _knownNodes;
        private int _observedRevision;
        private int _periodicNodeCursor;
        private ulong _processAfterFrame;
        private ulong _nextPeriodicCheckFrame;
        private bool _scanPending;
        private bool _reportedRemovalFailure;

        public override string Name { get { return "TM:PE Junction Connections"; } }

        public static void ResetManagedConnections()
        {
            JunctionConnectionService instance = _instance;
            SimulationManager simulationManager = Singleton<SimulationManager>.instance;
            if (instance == null || simulationManager == null)
            {
                Core.Logger.Warning("TrafficOptimizer has no active city service; no managed TM:PE connections were reset.");
                return;
            }

            int cityGeneration = _cityGeneration;
            try
            {
                simulationManager.AddAction(delegate
                {
                    if (object.ReferenceEquals(_instance, instance) &&
                        cityGeneration == _cityGeneration &&
                        GameState.CityLoaded)
                        instance.RemoveOwnedConnections();
                });
            }
            catch (Exception ex)
            {
                Core.Logger.Warning("Could not schedule TM:PE connection reset: " + ex.Message);
            }
        }

        public static void OnCityLoaded()
        {
            int previousCityGeneration = _cityGeneration;
            _cityGeneration++;
            if (_instance != null)
            {
                TMPEBridge.ResetCache();
                _instance.LogUnresolvedConnections(
                    previousCityGeneration,
                    "a different city was loaded");
                _instance._ownedConnections.Clear();
                _instance._reportedRemovalFailure = false;
                _instance._periodicNodeCursor = 0;
                _instance._nextPeriodicCheckFrame = GameState.SimulationFrame;
                _instance.CaptureBaseline();
            }
        }

        public static void OnCityUnloading()
        {
            int unloadingCityGeneration = _cityGeneration;
            _cityGeneration++;
            if (_instance != null)
            {
                _instance.RemoveOwnedConnections();
                _instance.LogUnresolvedConnections(
                    unloadingCityGeneration,
                    "the city was unloaded");
                _instance._knownNodes = null;
                _instance._periodicNodeCursor = 0;
                _instance._scanPending = false;
                _instance._ownedConnections.Clear();
                _instance._reportedRemovalFailure = false;
            }
            TMPEBridge.ResetCache();
        }

        protected override void OnInitialize()
        {
            _instance = this;
            _serviceGeneration++;
            _periodicNodeCursor = 0;
            _nextPeriodicCheckFrame = 0;
            if (GameState.CityLoaded)
                CaptureBaseline();
        }

        protected override void OnUpdate()
        {
            if (!GameState.CityLoaded)
                return;

            if (!Config.Data.CanAutomaticallyConfigureLaneConnections)
            {
                _scanPending = false;
                RemoveOwnedConnections();
                return;
            }

            if ((DateTime.Now - GameState.CityLoadedTime).TotalSeconds < Config.Data.StartupDelaySeconds)
                return;

            int revision = NetworkChangePatch.Revision;
            if (revision != _observedRevision)
            {
                _observedRevision = revision;
                _scanPending = true;
                _processAfterFrame = GameState.SimulationFrame + DebounceFrames;
            }

            if (_scanPending && GameState.SimulationFrame >= _processAfterFrame)
            {
                _scanPending = false;
                ScanChangedNodes();
            }

            if (GameState.SimulationFrame >= _nextPeriodicCheckFrame)
            {
                _nextPeriodicCheckFrame = GameState.SimulationFrame + PeriodicCheckFrames;
                ScanPeriodicJunctionBatch();
            }
        }

        private void ScanPeriodicJunctionBatch()
        {
            if (!Config.Data.CanAutomaticallyConfigureLaneConnections)
                return;

            NetManager manager = Singleton<NetManager>.instance;
            if (manager == null || manager.m_nodes.m_buffer == null)
                return;

            int nodeCount = Math.Min((int)manager.m_nodes.m_size, manager.m_nodes.m_buffer.Length);
            if (nodeCount == 0)
                return;

            int checkedNodes = 0;
            while (checkedNodes < PeriodicNodeBatchSize)
            {
                if (_periodicNodeCursor >= nodeCount)
                    _periodicNodeCursor = 0;

                ushort nodeId = (ushort)_periodicNodeCursor++;
                checkedNodes++;
                NetNode node = manager.m_nodes.m_buffer[nodeId];
                if ((node.m_flags & NetNode.Flags.Created) == 0 || CountNodeSegments(node) < 3)
                    continue;

                TryConfigureNode(nodeId, node);
            }
        }

        private static int CountNodeSegments(NetNode node)
        {
            int count = 0;
            if (node.m_segment0 != 0) count++;
            if (node.m_segment1 != 0) count++;
            if (node.m_segment2 != 0) count++;
            if (node.m_segment3 != 0) count++;
            if (node.m_segment4 != 0) count++;
            if (node.m_segment5 != 0) count++;
            if (node.m_segment6 != 0) count++;
            if (node.m_segment7 != 0) count++;
            return count;
        }

        protected override void OnShutdown()
        {
            _serviceGeneration++;
            QueueOwnedConnectionCleanup();
            _knownNodes = null;
            _periodicNodeCursor = 0;
            _scanPending = false;
            if (object.ReferenceEquals(_instance, this))
                _instance = null;
        }

        private void CaptureBaseline()
        {
            NetManager manager = Singleton<NetManager>.instance;
            if (manager == null || manager.m_nodes.m_buffer == null)
                return;

            _knownNodes = new NodeSignature[manager.m_nodes.m_buffer.Length];
            for (int i = 0; i < _knownNodes.Length; i++)
                _knownNodes[i] = ReadSignature(manager.m_nodes.m_buffer[i]);

            _observedRevision = NetworkChangePatch.Revision;
            _scanPending = false;
        }

        private void ScanChangedNodes()
        {
            NetManager manager = Singleton<NetManager>.instance;
            if (manager == null || manager.m_nodes.m_buffer == null)
                return;

            if (_knownNodes == null || _knownNodes.Length != manager.m_nodes.m_buffer.Length)
            {
                CaptureBaseline();
                return;
            }

            for (int i = 0; i < _knownNodes.Length; i++)
            {
                NetNode node = manager.m_nodes.m_buffer[i];
                NodeSignature current = ReadSignature(node);
                if (_knownNodes[i].Equals(current))
                    continue;

                _knownNodes[i] = current;
                if (current.Created && Config.Data.CanAutomaticallyConfigureLaneConnections)
                    TryConfigureNode((ushort)i, node);
            }
        }

        private static NodeSignature ReadSignature(NetNode node)
        {
            if ((node.m_flags & NetNode.Flags.Created) == 0)
                return new NodeSignature();

            return new NodeSignature(
                node.m_segment0, node.m_segment1, node.m_segment2, node.m_segment3,
                node.m_segment4, node.m_segment5, node.m_segment6, node.m_segment7);
        }

        private static void TryConfigureNode(ushort nodeId, NetNode node)
        {
            if (!Config.Data.CanAutomaticallyConfigureLaneConnections)
                return;

            object manager;
            MethodInfo hasConnections;
            MethodInfo addConnection;
            MethodInfo removeConnection;
            object transitionGroup;
            if (!TMPEBridge.TryGetLaneConnectionApi(
                    out manager, out hasConnections, out addConnection,
                    out removeConnection, out transitionGroup))
                return;

            List<Connection> added = new List<Connection>();
            try
            {
                if ((bool)hasConnections.Invoke(manager, new object[] { nodeId }))
                    return;

                List<Approach> approaches = BuildApproaches(nodeId, node);
                if (approaches.Count < 3)
                    return;

                if (HasExistingLaneArrowOverrides(approaches))
                {
                    Core.Logger.Debug("Skipped node " + nodeId + " because TM:PE lane arrows are customized or could not be verified.");
                    return;
                }

                JunctionProfile profile = BuildProfile(approaches);
                if (!profile.IsSupported)
                {
                    Core.Logger.Debug("Skipped unsupported " + profile.Shape +
                                      " TM:PE profile at node " + nodeId + ".");
                    return;
                }

                List<Connection> connections = BuildConnections(approaches, profile.Shape);
                if (!HasCompleteCoverage(approaches, connections) ||
                    connections.Count == 0 || connections.Count > MaximumConnectionsPerNode)
                    return;

                added = new List<Connection>(connections.Count);
                for (int i = 0; i < connections.Count; i++)
                {
                    Connection connection = connections[i];
                    if (!TMPEBridge.TryAddLaneConnection(
                            manager,
                            addConnection,
                            connection.FromLane,
                            connection.ToLane,
                            connection.AtStartNode,
                            transitionGroup))
                    {
                        Rollback(nodeId, manager, removeConnection, transitionGroup, added);
                        added.Clear();
                        return;
                    }

                    added.Add(connection);
                }

                _instance.TrackOwnedConnections(nodeId, added);
                Core.Logger.Debug("Applied " + profile + " lane template with " + connections.Count +
                                  " TM:PE connections at node " + nodeId + ".");
                added.Clear();

            }
            catch (Exception ex)
            {
                Rollback(nodeId, manager, removeConnection, transitionGroup, added);
                added.Clear();
                Core.Logger.Warning("TM:PE lane connections skipped at node " + nodeId + ": " + ex.Message);
            }
        }

        private static bool HasExistingLaneArrowOverrides(List<Approach> approaches)
        {
            HashSet<uint> checkedLanes = new HashSet<uint>();
            for (int i = 0; i < approaches.Count; i++)
            {
                Approach approach = approaches[i];
                for (int direction = 0; direction < 2; direction++)
                {
                    List<LaneEnd> lanes = direction == 0 ? approach.Incoming : approach.Outgoing;
                    for (int j = 0; j < lanes.Count; j++)
                    {
                        LaneEnd lane = lanes[j];
                        if (!checkedLanes.Add(lane.LaneId))
                            continue;

                        int currentArrows;
                        if (!TMPEBridge.TryReadFinalLaneArrows(lane.LaneId, out currentArrows))
                            return true;

                        int defaultArrows = GetLaneTurnMask(lane.Flags);
                        if (currentArrows != defaultArrows)
                            return true;
                    }
                }
            }

            return false;
        }

        internal void TrackOwnedConnections(ushort nodeId, List<Connection> connections)
        {
            List<Connection> owned;
            if (!_ownedConnections.TryGetValue(nodeId, out owned))
            {
                owned = new List<Connection>(connections.Count);
                _ownedConnections.Add(nodeId, owned);
            }

            owned.AddRange(connections);
        }

        internal int OwnedConnectionCount
        {
            get { return CountOwnedConnections(); }
        }

        internal int RemoveOwnedConnections()
        {
            if (_ownedConnections.Count == 0)
                return 0;

            object manager;
            MethodInfo hasConnections;
            MethodInfo addConnection;
            MethodInfo removeConnection;
            object transitionGroup;
            if (!TMPEBridge.TryGetLaneConnectionApi(
                    out manager, out hasConnections, out addConnection,
                    out removeConnection, out transitionGroup))
            {
                if (!_reportedRemovalFailure)
                {
                    Core.Logger.Warning(
                        "Could not resolve TM:PE removal API; no owned lane connections were removed.");
                    _reportedRemovalFailure = true;
                }
                return 0;
            }

            int removed = 0;
            int remaining = 0;
            List<ushort> completedNodes = new List<ushort>();
            foreach (KeyValuePair<ushort, List<Connection>> entry in _ownedConnections)
            {
                List<Connection> owned = entry.Value;
                for (int i = owned.Count - 1; i >= 0; i--)
                {
                    Connection connection = owned[i];
                    if (TMPEBridge.TryRemoveLaneConnection(
                            manager,
                            removeConnection,
                            connection.FromLane,
                            connection.ToLane,
                            connection.AtStartNode,
                            transitionGroup))
                    {
                        owned.RemoveAt(i);
                        removed++;
                    }
                }

                if (owned.Count == 0)
                    completedNodes.Add(entry.Key);
                else
                    remaining += owned.Count;
            }

            for (int i = 0; i < completedNodes.Count; i++)
                _ownedConnections.Remove(completedNodes[i]);

            if (remaining > 0)
            {
                if (removed > 0 || !_reportedRemovalFailure)
                    Core.Logger.Warning(
                        "TM:PE cleanup incomplete: removed " + removed +
                        " owned lane connections; " + remaining +
                        " remain tracked for retry in this city. Manual settings were not cleared.");
                _reportedRemovalFailure = true;
            }
            else
            {
                if (removed > 0)
                    Core.Logger.Info(
                        "Removed all " + removed +
                        " TrafficOptimizer-owned TM:PE lane connections.");
                _reportedRemovalFailure = false;
            }

            return removed;
        }

        private int CountOwnedConnections()
        {
            int count = 0;
            foreach (List<Connection> connections in _ownedConnections.Values)
                count += connections.Count;
            return count;
        }

        private void LogUnresolvedConnections(
            int cityGeneration,
            string reason)
        {
            if (_ownedConnections.Count == 0)
                return;

            Core.Logger.Warning(
                "TrafficOptimizer could not remove " + CountOwnedConnections() +
                " owned TM:PE lane connections before " + reason +
                " (city generation " + cityGeneration +
                "). The lane IDs are being discarded and will not be retried against another city.");

            foreach (KeyValuePair<ushort, List<Connection>> entry in _ownedConnections)
            {
                List<Connection> connections = entry.Value;
                for (int i = 0; i < connections.Count; i++)
                {
                    Connection connection = connections[i];
                    Core.Logger.Warning(
                        "Unresolved owned TM:PE connection: city generation=" +
                        cityGeneration + ", node=" + entry.Key +
                        ", from lane=" + connection.FromLane +
                        ", to lane=" + connection.ToLane +
                        ", at start node=" + connection.AtStartNode + ".");
                }
            }
        }

        private void QueueOwnedConnectionCleanup()
        {
            if (_ownedConnections.Count == 0)
            {
                TMPEBridge.ResetCache();
                return;
            }

            SimulationManager simulationManager = Singleton<SimulationManager>.instance;
            if (simulationManager == null)
            {
                Core.Logger.Warning("SimulationManager unavailable; TrafficOptimizer-owned TM:PE connections could not be cleaned up.");
                LogUnresolvedConnections(
                    _cityGeneration,
                    "mod shutdown because the simulation manager was unavailable");
                TMPEBridge.ResetCache();
                return;
            }

            int cityGeneration = _cityGeneration;
            int serviceGeneration = _serviceGeneration;
            try
            {
                simulationManager.AddAction(delegate
                {
                    if (cityGeneration == _cityGeneration &&
                        serviceGeneration == _serviceGeneration &&
                        GameState.CityLoaded)
                    {
                        RemoveOwnedConnections();
                        LogUnresolvedConnections(
                            cityGeneration,
                            "mod shutdown");
                        TMPEBridge.ResetCache();
                    }
                    else
                    {
                        LogUnresolvedConnections(
                            cityGeneration,
                            "deferred cleanup was invalidated by a city or service change");
                    }
                });
            }
            catch (Exception ex)
            {
                Core.Logger.Warning("Could not schedule TM:PE connection cleanup: " + ex.Message);
                LogUnresolvedConnections(
                    cityGeneration,
                    "mod shutdown because cleanup could not be scheduled");
                TMPEBridge.ResetCache();
            }
        }

        private static List<Approach> BuildApproaches(ushort nodeId, NetNode node)
        {
            List<Approach> approaches = new List<Approach>(8);
            NetManager manager = Singleton<NetManager>.instance;
            if (manager == null || manager.m_segments.m_buffer == null)
                return approaches;

            for (int i = 0; i < 8; i++)
            {
                ushort segmentId = GetSegmentId(node, i);
                if (segmentId == 0 || segmentId >= manager.m_segments.m_buffer.Length)
                    continue;

                NetSegment segment = manager.m_segments.m_buffer[segmentId];
                if ((segment.m_flags & NetSegment.Flags.Created) == 0 || segment.Info == null)
                    continue;

                bool isStartNode;
                if (segment.m_startNode == nodeId)
                    isStartNode = true;
                else if (segment.m_endNode == nodeId)
                    isStartNode = false;
                else
                    continue;

                Vector3 outward = isStartNode ? segment.m_startDirection : -segment.m_endDirection;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.001f)
                    continue;

                Approach approach = new Approach(segmentId, isStartNode, outward.normalized);
                if (!ReadVehicleLanes(manager, segmentId, segment, node.m_position, approach))
                    continue;

                approach.Incoming.Sort(CompareLanePositionDescending);
                approach.Outgoing.Sort(CompareLanePositionDescending);

                approaches.Add(approach);
            }

            return approaches;
        }

        private static bool ReadVehicleLanes(
            NetManager manager,
            ushort segmentId,
            NetSegment segment,
            Vector3 nodePosition,
            Approach approach)
        {
            NetInfo.Lane[] laneInfos = segment.Info.m_lanes;
            if (laneInfos == null || laneInfos.Length == 0 || manager.m_lanes.m_buffer == null)
                return false;

            bool invert = (segment.m_flags & NetSegment.Flags.Invert) != 0;
            uint laneId = segment.m_lanes;
            int laneIndex = 0;
            while (laneId != 0 && laneIndex < laneInfos.Length)
            {
                if (laneId >= manager.m_lanes.m_buffer.Length)
                    return false;

                NetLane lane = manager.m_lanes.m_buffer[laneId];
                NetInfo.Lane laneInfo = laneInfos[laneIndex];
                if (lane.m_segment == segmentId &&
                    (laneInfo.m_laneType & NetInfo.LaneType.Vehicle) != 0 &&
                    (laneInfo.m_vehicleType & VehicleInfo.VehicleType.Car) != 0)
                {
                    bool forward = (laneInfo.m_direction & NetInfo.Direction.Forward) != 0;
                    bool backward = (laneInfo.m_direction & NetInfo.Direction.Backward) != 0;
                    if (invert)
                    {
                        bool swap = forward;
                        forward = backward;
                        backward = swap;
                    }

                    bool inbound = approach.AtStartNode ? backward : forward;
                    bool outbound = approach.AtStartNode ? forward : backward;
                    Vector3 laneEndpoint = approach.AtStartNode ? lane.m_bezier.a : lane.m_bezier.d;
                    if (inbound)
                        approach.Incoming.Add(new LaneEnd(
                            laneId,
                            approach.AtStartNode,
                            lane.m_flags,
                            GetLateralPosition(laneEndpoint, nodePosition, -approach.OutwardDirection)));
                    if (outbound)
                        approach.Outgoing.Add(new LaneEnd(
                            laneId,
                            approach.AtStartNode,
                            lane.m_flags,
                            GetLateralPosition(laneEndpoint, nodePosition, approach.OutwardDirection)));
                }

                laneId = lane.m_nextLane;
                laneIndex++;
            }

                 return laneIndex == laneInfos.Length &&
                     (approach.Incoming.Count > 0 || approach.Outgoing.Count > 0);
        }

        private static List<Connection> BuildConnections(
            List<Approach> approaches,
            JunctionShape shape)
        {
            List<Connection> connections = new List<Connection>();
            for (int i = 0; i < approaches.Count; i++)
            {
                Approach from = approaches[i];
                Vector3 inboundDirection = -from.OutwardDirection;
                for (int laneIndex = 0; laneIndex < from.Incoming.Count; laneIndex++)
                {
                    LaneEnd incoming = from.Incoming[laneIndex];
                    int laneTurns = GetLaneTurnMask(incoming.Flags);

                    for (int j = 0; j < approaches.Count; j++)
                    {
                        if (i == j)
                            continue;

                        Approach to = approaches[j];
                        int movement = GetMovementMask(inboundDirection, to.OutwardDirection, shape);
                        if (movement == 0 || (laneTurns != 0 && (laneTurns & movement) == 0))
                            continue;

                        List<LaneEnd> targets = SelectTemplateTargets(
                            from, incoming, to, movement);
                        for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
                        {
                            connections.Add(new Connection(
                                incoming.LaneId,
                                targets[targetIndex].LaneId,
                                incoming.AtStartNode));
                        }
                    }
                }
            }

            return connections;
        }

        private static int GetLaneTurnMask(ushort laneFlags)
        {
            int mask = 0;
            if ((laneFlags & (ushort)NetLane.Flags.Left) != 0)
                mask |= 1;
            if ((laneFlags & (ushort)NetLane.Flags.Forward) != 0)
                mask |= 2;
            if ((laneFlags & (ushort)NetLane.Flags.Right) != 0)
                mask |= 4;
            return mask;
        }

        private static int GetMovementMask(
            Vector3 inbound,
            Vector3 outbound,
            JunctionShape shape)
        {
            float dot = inbound.x * outbound.x + inbound.z * outbound.z;
            float straightThreshold = shape == JunctionShape.Y ? 0.82f : 0.65f;
            if (dot > straightThreshold)
                return 2;
            if (dot < -0.95f)
                return 0;

            float cross = inbound.z * outbound.x - inbound.x * outbound.z;
            return cross < 0f ? 1 : 4;
        }

        private static List<LaneEnd> SelectTemplateTargets(
            Approach source,
            LaneEnd incoming,
            Approach target,
            int movement)
        {
            List<LaneEnd> selected = new List<LaneEnd>();
            if (target.Outgoing.Count == 0)
                return selected;

            int sourceRank = source.Incoming.IndexOf(incoming);
            int sourceCount = source.Incoming.Count;
            int targetCount = target.Outgoing.Count;
            if (sourceRank < 0 || sourceCount == 0)
                return selected;

            int targetIndex;
            if (movement == 1)
            {
                targetIndex = 0;
            }
            else if (movement == 4)
            {
                targetIndex = targetCount - 1;
            }
            else
            {
                targetIndex = sourceRank * targetCount / sourceCount;
            }

            if (targetIndex >= targetCount)
                targetIndex = targetCount - 1;

            selected.Add(target.Outgoing[targetIndex]);

            return selected;
        }

        private static float GetLateralPosition(
            Vector3 laneEndpoint,
            Vector3 nodePosition,
            Vector3 travelDirection)
        {
            Vector3 left = new Vector3(-travelDirection.z, 0f, travelDirection.x);
            Vector3 offset = laneEndpoint - nodePosition;
            return offset.x * left.x + offset.z * left.z;
        }

        private static int CompareLanePositionDescending(LaneEnd left, LaneEnd right)
        {
            return right.LateralPosition.CompareTo(left.LateralPosition);
        }

        private static bool HasCompleteCoverage(List<Approach> approaches, List<Connection> connections)
        {
            HashSet<uint> incoming = new HashSet<uint>();
            HashSet<uint> outgoing = new HashSet<uint>();
            HashSet<uint> reached = new HashSet<uint>();
            HashSet<uint> served = new HashSet<uint>();

            for (int i = 0; i < approaches.Count; i++)
            {
                for (int j = 0; j < approaches[i].Incoming.Count; j++)
                    incoming.Add(approaches[i].Incoming[j].LaneId);
                for (int j = 0; j < approaches[i].Outgoing.Count; j++)
                    outgoing.Add(approaches[i].Outgoing[j].LaneId);
            }

            for (int i = 0; i < connections.Count; i++)
            {
                served.Add(connections[i].FromLane);
                reached.Add(connections[i].ToLane);
            }

            if (incoming.Count == 0 || outgoing.Count == 0 || incoming.Count != served.Count)
                return false;

            foreach (uint laneId in incoming)
                if (!served.Contains(laneId)) return false;
            foreach (uint laneId in outgoing)
                if (!reached.Contains(laneId)) return false;

            return true;
        }

        private static JunctionProfile BuildProfile(List<Approach> approaches)
        {
            JunctionShape shape;
            if (approaches.Count == 3)
            {
                for (int i = 0; i < approaches.Count; i++)
                {
                    for (int j = i + 1; j < approaches.Count; j++)
                    {
                        if (Vector3.Dot(approaches[i].OutwardDirection, approaches[j].OutwardDirection) < -0.75f)
                        {
                            int thirdIndex = 3 - i - j;
                            Vector3 axis = (approaches[i].OutwardDirection - approaches[j].OutwardDirection).normalized;
                            float sideAngle = Math.Abs(Vector3.Dot(axis, approaches[thirdIndex].OutwardDirection));
                            shape = sideAngle < 0.35f ? JunctionShape.T : JunctionShape.Y;
                            return CreateProfile(approaches, shape);
                        }
                    }
                }
                return CreateProfile(approaches, JunctionShape.Y);
            }

            if (approaches.Count == 4)
            {
                int oppositePairs = 0;
                for (int i = 0; i < approaches.Count; i++)
                    for (int j = i + 1; j < approaches.Count; j++)
                        if (Vector3.Dot(approaches[i].OutwardDirection, approaches[j].OutwardDirection) < -0.75f)
                            oppositePairs++;
                shape = oppositePairs >= 2 ? JunctionShape.X : JunctionShape.FourWay;
                return CreateProfile(approaches, shape);
            }
            return CreateProfile(approaches, JunctionShape.MultiWay);
        }

        private static JunctionProfile CreateProfile(
            List<Approach> approaches,
            JunctionShape shape)
        {
            int minimumIncoming = int.MaxValue;
            int maximumIncoming = 0;
            int minimumOutgoing = int.MaxValue;
            int maximumOutgoing = 0;
            bool bidirectional = true;

            for (int i = 0; i < approaches.Count; i++)
            {
                int incoming = approaches[i].Incoming.Count;
                int outgoing = approaches[i].Outgoing.Count;
                minimumIncoming = Math.Min(minimumIncoming, incoming);
                maximumIncoming = Math.Max(maximumIncoming, incoming);
                minimumOutgoing = Math.Min(minimumOutgoing, outgoing);
                maximumOutgoing = Math.Max(maximumOutgoing, outgoing);
                bidirectional = bidirectional && incoming > 0 && outgoing > 0;
            }

            return new JunctionProfile(
                shape,
                approaches.Count,
                minimumIncoming,
                maximumIncoming,
                minimumOutgoing,
                maximumOutgoing,
                bidirectional);
        }

        private static ushort GetSegmentId(NetNode node, int index)
        {
            switch (index)
            {
                case 0: return node.m_segment0;
                case 1: return node.m_segment1;
                case 2: return node.m_segment2;
                case 3: return node.m_segment3;
                case 4: return node.m_segment4;
                case 5: return node.m_segment5;
                case 6: return node.m_segment6;
                default: return node.m_segment7;
            }
        }

        private static void Rollback(
            ushort nodeId,
            object manager,
            MethodInfo removeMethod,
            object transitionGroup,
            List<Connection> added)
        {
            List<Connection> notRemoved = new List<Connection>();
            for (int i = added.Count - 1; i >= 0; i--)
            {
                Connection connection = added[i];
                if (!TMPEBridge.TryRemoveLaneConnection(
                        manager,
                        removeMethod,
                        connection.FromLane,
                        connection.ToLane,
                        connection.AtStartNode,
                        transitionGroup))
                {
                    notRemoved.Add(connection);
                }
            }

            if (notRemoved.Count > 0 && _instance != null)
                _instance.TrackOwnedConnections(nodeId, notRemoved);
        }

        private sealed class Approach
        {
            public readonly ushort SegmentId;
            public readonly bool AtStartNode;
            public readonly Vector3 OutwardDirection;
            public readonly List<LaneEnd> Incoming = new List<LaneEnd>();
            public readonly List<LaneEnd> Outgoing = new List<LaneEnd>();

            public Approach(ushort segmentId, bool atStartNode, Vector3 outwardDirection)
            {
                SegmentId = segmentId;
                AtStartNode = atStartNode;
                OutwardDirection = outwardDirection;
            }
        }

        private sealed class LaneEnd
        {
            public readonly uint LaneId;
            public readonly bool AtStartNode;
            public readonly ushort Flags;
            public readonly float LateralPosition;

            public LaneEnd(uint laneId, bool atStartNode, ushort flags, float lateralPosition)
            {
                LaneId = laneId;
                AtStartNode = atStartNode;
                Flags = flags;
                LateralPosition = lateralPosition;
            }
        }

        private enum JunctionShape
        {
            T,
            Y,
            X,
            FourWay,
            MultiWay
        }

        private sealed class JunctionProfile
        {
            public readonly JunctionShape Shape;
            public readonly int ApproachCount;
            public readonly int MinimumIncomingLanes;
            public readonly int MaximumIncomingLanes;
            public readonly int MinimumOutgoingLanes;
            public readonly int MaximumOutgoingLanes;
            public readonly bool IsSupported;

            public JunctionProfile(
                JunctionShape shape,
                int approachCount,
                int minimumIncomingLanes,
                int maximumIncomingLanes,
                int minimumOutgoingLanes,
                int maximumOutgoingLanes,
                bool isSupported)
            {
                Shape = shape;
                ApproachCount = approachCount;
                MinimumIncomingLanes = minimumIncomingLanes;
                MaximumIncomingLanes = maximumIncomingLanes;
                MinimumOutgoingLanes = minimumOutgoingLanes;
                MaximumOutgoingLanes = maximumOutgoingLanes;
                IsSupported = isSupported;
            }

            public override string ToString()
            {
                  return Shape + "-way in=" + MinimumIncomingLanes + ".." + MaximumIncomingLanes +
                      ", out=" + MinimumOutgoingLanes + ".." + MaximumOutgoingLanes;
            }
        }

        internal struct Connection
        {
            public readonly uint FromLane;
            public readonly uint ToLane;
            public readonly bool AtStartNode;

            public Connection(uint fromLane, uint toLane, bool atStartNode)
            {
                FromLane = fromLane;
                ToLane = toLane;
                AtStartNode = atStartNode;
            }
        }

        private struct NodeSignature : IEquatable<NodeSignature>
        {
            public readonly bool Created;
            private readonly ushort _segment0;
            private readonly ushort _segment1;
            private readonly ushort _segment2;
            private readonly ushort _segment3;
            private readonly ushort _segment4;
            private readonly ushort _segment5;
            private readonly ushort _segment6;
            private readonly ushort _segment7;

            public NodeSignature(
                ushort segment0, ushort segment1, ushort segment2, ushort segment3,
                ushort segment4, ushort segment5, ushort segment6, ushort segment7)
            {
                Created = true;
                _segment0 = segment0;
                _segment1 = segment1;
                _segment2 = segment2;
                _segment3 = segment3;
                _segment4 = segment4;
                _segment5 = segment5;
                _segment6 = segment6;
                _segment7 = segment7;
            }

            public bool Equals(NodeSignature other)
            {
                return Created == other.Created && _segment0 == other._segment0 &&
                       _segment1 == other._segment1 && _segment2 == other._segment2 &&
                       _segment3 == other._segment3 && _segment4 == other._segment4 &&
                       _segment5 == other._segment5 && _segment6 == other._segment6 &&
                       _segment7 == other._segment7;
            }
        }
    }
}