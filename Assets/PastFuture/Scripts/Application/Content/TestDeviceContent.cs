using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The M5 test devices (ADR-618, 2026-12-17 user choice): a light in the start room on the uninterrupted supply, and a
    /// light and a camera in the residential lane behind one breaker. Not story content: ids are in the TestFixture range
    /// and every name says "테스트". Every position, distance and text here is provisional.
    /// </summary>
    public static class TestDeviceContent
    {
        public static readonly EntityId RoomLight = new EntityId(900521);
        public static readonly EntityId LaneLight = new EntityId(900522);
        public static readonly EntityId Camera = new EntityId(900523);
        public static readonly EntityId Breaker = new EntityId(900524);

        public static readonly KnowledgeKey BenchRecordKey = new KnowledgeKey("TestMystery.Record.Bench");
        public const string BenchRecordText = "CCTV 기록(테스트): 테스트 주민이 골목 가운데 벤치 옆에 서 있다.";
        public static readonly KnowledgeKey CounterRecordKey = new KnowledgeKey("TestMystery.Record.Counter");
        public const string CounterRecordText = "CCTV 기록(테스트): 테스트 점원이 가게 카운터 옆에 서 있다.";

        /// <summary>On the lane's west wall (inner face x = -3), between the counter and the middle bench.</summary>
        public static readonly WorldPosition CameraPosition = new WorldPosition(-2.85f, 2.4f, -15f);

        public static DeviceNetworkDefinition Create() => new DeviceNetworkDefinition(
            new[]
            {
                new DeviceDefinition(RoomLight, "테스트 방 조명", DeviceFunction.Light, EntityId.None, new WorldPosition(0, 2.5f, 0.3f), new WorldPosition(0.6f, 0.1f, 0.6f)),
                new DeviceDefinition(LaneLight, "테스트 골목 조명", DeviceFunction.Light, Breaker, new WorldPosition(-2.9f, 2.4f, -18f), new WorldPosition(0.2f, 0.25f, 0.7f)),
                new DeviceDefinition(Camera, "테스트 골목 CCTV", DeviceFunction.Camera, Breaker, CameraPosition, new WorldPosition(0.3f, 0.2f, 0.2f)),
                new DeviceDefinition(Breaker, "테스트 골목 차단기", DeviceFunction.Breaker, EntityId.None, new WorldPosition(-2.94f, 1.3f, -20f), new WorldPosition(0.12f, 0.5f, 0.35f)),
            },
            new[]
            {
                new RecordingDefinition(Camera, TestMysteryContent.Resident, 0, BenchRecordKey, BenchRecordText),
                new RecordingDefinition(Camera, TestShopContent.Keeper, 0, CounterRecordKey, CounterRecordText),
            },
            new PerceptionProfile(8f, 0, 1f, null, 0),
            RoomLight);
    }
}
