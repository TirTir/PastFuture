using PastFuture.Application.Abilities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    /// <summary>Only player-visible status and the item the adapter actually probed. No world/store escapes to the HUD.</summary>
    public sealed class PlayerHudReader
    {
        private readonly LoopRuntime _loop;
        private readonly ItemInteractionService _items;
        private readonly TelekinesisService _telekinesis;
        public PlayerHudReader(LoopRuntime loop, ItemInteractionService items, TelekinesisService telekinesis)
        { _loop = loop; _items = items; _telekinesis = telekinesis; }

        /// <summary>"[E] 말 걸기" for an NPC the protagonist can ask within reach (ADR-605). No answer or truth is shown.</summary>
        public string TalkHint(EntityId npc, float distance) =>
            IsActive && !IsChoosing && (_loop.Investigation.CanTalkTo(npc) || _loop.Investigation.HasTopics(npc)) && distance <= _loop.Investigation.Reach ? "[E] 말 걸기" : null;

        /// <summary>What E does at the assessor within reach (ADR-619), or null. It does not say whether a document is useful.</summary>
        public string AssessorHint(EntityId npc, float distance)
        {
            if (!IsActive || IsChoosing || !_loop.Investigation.IsAssessor(npc) || distance > _loop.Investigation.Reach) return null;
            foreach (var held in _items.GetHeldItems(_loop.Protagonist))
                if (_loop.Investigation.CanSubmit(held)) return "[E] 자료 제출 · " + _loop.Investigation.NameOf(held) + " (돌려받을 수 없음)";
            return _loop.Investigation.ReportsHearsay ? "[E] 전해 들은 말 알리기" : _loop.Investigation.CanReport ? "[E] 들은 증언 알리기" : "[E] 판단 묻기";
        }

        /// <summary>How the protagonist came to know someone's words by way of another person (ADR-624), or null when it did not.</summary>
        public string HearsayText(Domain.Knowledge.KnowledgeKey key) => HearsayLabel(_loop.Investigation.HearsayName(key));
        public static string HearsayLabel(string name) => name == null ? null : name + "에게 전해 들음 · 직접 들은 말 아님";

        /// <summary>
        /// "[R] 읽기" for a held document, or for an aimed-at document within reach (ADR-605), also before the choice of an
        /// ability (ADR-642). For an item with several records it names the one R opens next.
        /// </summary>
        public string ReadHint(EntityId item, float distance, bool held, string record = null)
        {
            if (!IsActive || !_loop.Investigation.IsDocument(item) || !(held || distance <= _loop.Investigation.Reach)) return null;
            return record == null ? "[R] 읽기" : "[R] " + _loop.Investigation.NameOf(item) + " 보기 · " + record;
        }
        /// <summary>What E or F does to the aimed-at device, or null (ADR-618). It does not say whether a camera has anything new.</summary>
        public string DeviceHint(EntityId device)
        {
            var devices = _loop.Devices;
            if (!IsActive || IsChoosing) return null;
            if (devices.IsBreaker(device)) return !devices.IsWithinHandReach(device) ? null : devices.IsOn(device) ? "[E] 차단기 내리기" : "[E] 차단기 올리기";
            // ADR-623: by hand, with any ability. It does not say whether there is anything new to copy.
            if (devices.IsRecorder(device))
                return !devices.IsWithinHandReach(device) ? null : !devices.IsPowered(device) ? "전원 없음"
                    : devices.HoldsCard ? "[E] CCTV 최신 기록을 카드에 복사" : "기록 카드를 들고 있어야 복사할 수 있음";
            if (!devices.IsAvailable || !devices.IsWithinRange(device)) return null;
            if (!devices.IsPowered(device)) return "전원 없음";
            return devices.Definition.Find(device).Function == Domain.Devices.DeviceFunction.Camera ? "[F] CCTV 기록 읽기" : devices.IsOn(device) ? "[F] 조명 끄기" : "[F] 조명 켜기";
        }
        /// <summary>
        /// What E does to the aimed-at facility door within reach (ADR-629), with the facility's business, which is posted
        /// publicly. From outside it never says whether the door is locked; from inside the lock can be seen and turned.
        /// </summary>
        public string FacilityDoorHint(EntityId facility)
        {
            var facilities = _loop.Facilities;
            var definition = facilities.Find(facility);
            if (!IsActive || IsChoosing || definition == null || !facilities.IsWithinHandReach(facility)) return null;
            var hours = $"{definition.OpensAtMinute / 60:00}:{definition.OpensAtMinute % 60:00}~{definition.ClosesAtMinute / 60:00}:{definition.ClosesAtMinute % 60:00}";
            var sign = definition.Name + (facilities.IsOpen(facility) ? " 영업 중" : " 영업 종료") + " (" + hours + ")";
            var action = facilities.IsDoorOpen(facility) ? "[E] 문 닫기"
                : facilities.IsLocked(facility) && facilities.IsProtagonistInside(facility) ? "[E] 잠금 풀고 문 열기" : "[E] 문 열기";
            return action + " · " + sign;
        }
        /// <summary>The protagonist's money line (ADR-606), or null in a loop without a shop.</summary>
        public string MoneyText => _loop.Commerce.Definition == null ? null
            : "잔액 " + _loop.Commerce.Balance.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원"
              + (_loop.Commerce.Work == Domain.Commerce.WorkStatus.Working ? " · 근무 중" : "");

        /// <summary>The protagonist's custody line while held (ADR-633): release time and whether the fine was paid.</summary>
        public string CustodyText
        {
            get
            {
                var held = _loop.Crime.Definition == null ? null : _loop.Crime.HeldCustody;
                if (held == null) return null;
                var fine = held.Fine.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원";
                return $"체포되어 구금 중 · 석방 Day {held.ReleaseAt.Day} {held.ReleaseAt.Hour:00}:{held.ReleaseAt.Minute:00} · 벌금 {fine} "
                    + (held.FinePaid ? "냄" : "미납");
            }
        }

        /// <summary>The protagonist's bus line while riding (ADR-634): where the bus goes and when it arrives.</summary>
        public string RideText
        {
            get
            {
                var ride = _loop.Transit.Ride;
                if (ride == null) return null;
                var trip = _loop.Transit.Definition.FindTrip(ride.From, ride.Departs);
                return (Time < trip.Departs ? $"버스 탑승 · {Clock(trip.Departs)} 출발" : "버스 이동 중") + $" · {trip.To.Name} {Clock(trip.Arrives)} 도착 예정";
            }
        }

        /// <summary>
        /// At a stop (ADR-634): the posted next departure, its destination and fare, or that no bus is left; null away from one.
        /// </summary>
        public string StopHint(bool aimingAtBus)
        {
            var transit = _loop.Transit;
            if (!IsActive || IsChoosing || transit.Definition == null || transit.Ride != null) return null;
            var stop = transit.StopNearby;
            if (stop == null) return null;
            var trip = transit.NextFrom(stop);
            if (trip == null) return stop.Name + " · 남은 버스가 없습니다";
            var fare = transit.Definition.Fare.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원";
            var text = $"{trip.To.Name}행 {(trip.Departs.Day == Time.Day ? "" : $"Day {trip.Departs.Day} ")}{Clock(trip.Departs)} 출발 · 요금 {fare}";
            return aimingAtBus && transit.CanReachDoor ? "[E] 버스 타기 · " + text : stop.Name + " · 다음 버스 " + text;
        }

        private static string Clock(GameTime time) => $"{time.Hour:00}:{time.Minute:00}";

        /// <summary>"[E] 일 시작" for the keeper within reach while the job is open. Attendance is judged by the loop.</summary>
        public string WorkHint(EntityId npc, float distance) =>
            IsActive && !IsChoosing && _loop.Commerce.IsKeeper(npc) && _loop.Commerce.CanStartWork
                && distance <= _loop.Commerce.Definition.Reach ? "[E] 일 시작" : null;

        /// <summary>"[E] 사기" for an unsold product within reach; its price is shown on the shelf.</summary>
        public string BuyHint(EntityId item, float distance)
        {
            if (!IsActive || IsChoosing || !_loop.Commerce.IsForSale(item) || distance > _loop.Commerce.Definition.Reach) return null;
            var product = _loop.Commerce.Definition.FindProduct(item);
            return "[E] 사기 · " + product.Name + " " + product.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원";
        }

        /// <summary>How many endings this loop has recorded (ADR-607); a view shows a notice when it grows.</summary>
        public int EndingCount => _loop.World.Endings.Records.Count;

        /// <summary>The display name of this loop's latest ending, or null.</summary>
        public string LatestEnding
        {
            get
            {
                var records = _loop.World.Endings.Records;
                return records.Count == 0 ? null : Domain.Endings.EndingCatalog.DisplayName(records[records.Count - 1].Id);
            }
        }

        public GameTime Time => _loop.Simulation.Now;
        public int LoopSequence => _loop.Id.Sequence;
        public bool IsChoosing => _loop.Lifecycle == LoopLifecycleState.AwaitingAbilitySelection;
        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;
        public string AbilityName => _loop.Abilities.TryGetDefinition(_loop.World.Abilities.Selected, out var definition) ? definition.AbilityName : null;
        public string AbilityHint => _loop.Invisibility.IsAvailable || _loop.Invisibility.Active != null ? InvisibilityHint : _loop.Devices.IsAvailable ? "[F] 조준한 전자기기 · " + Domain.Abilities.TechnokinesisAbility.Range.ToString("0") + " m 이내" : _loop.Retrocognition.IsAvailable ? "[F] 과거 관찰 · " + Domain.Abilities.RetrocognitionAbility.Reach.ToString("0") + " m 안에 남은 과거" : _loop.MemoryReading.IsAvailable ? "[F] 기억 탐색 · 사람에게 " + Domain.Abilities.MemoryReadingAbility.Reach.ToString("0") + " m 이내로" : _loop.XRay.IsAvailable ? XRayHint : _loop.TimeControl.IsAvailable ? TimeControlHint : _loop.Precognition.IsAvailable ? "[F] 미래 예지"
            : _loop.Aerokinesis.IsAvailable ? (_loop.Aerokinesis.Pending != null ? "바람 처리 중" : "[F] 돌풍 · 전방 6 m의 물체를 밀기") : null;
        /// <summary>The protagonist cannot be seen now (ADR-617).</summary>
        public bool IsInvisible => _loop.Invisibility.Active != null;

        /// <summary>The running invisibility, its remaining game time and whether steps are heard, or how to use it (ADR-617).</summary>
        private string InvisibilityHint
        {
            get
            {
                var state = _loop.Invisibility.Active;
                if (state == null) return "[F] 투명화 · 발소리는 남음";
                var seconds = (_loop.Invisibility.Remaining.Milliseconds + 999) / 1000;
                return (state.IsInitial ? "첫 투명화 중" : "투명화 중 · [F] 끄기") + " · 남은 게임 시간 " + seconds + "초"
                    + (_loop.Invisibility.IsMakingSteps ? " · 발소리가 나는 중" : "");
            }
        }
        /// <summary>The running sight and its remaining game time, or how to use the ability (ADR-614).</summary>
        private string XRayHint
        {
            get
            {
                var vision = _loop.XRay.Active;
                if (vision == null) return "[F] 투시 · " + Domain.Abilities.XRayAbility.Range.ToString("0") + " m 이내";
                var seconds = (_loop.XRay.Remaining.Milliseconds + 999) / 1000;
                return (vision.IsInitial ? "첫 투시 중" : "투시 중 · [F] 끄기") + " · 남은 게임 시간 " + seconds + "초";
            }
        }
        /// <summary>The current stop and its remaining game time, or how to use the ability (ADR-613).</summary>
        private string TimeControlHint
        {
            get
            {
                var stop = _loop.TimeControl.Active;
                if (stop == null) return "[F] 조준한 물체 정지 · " + Domain.Abilities.TimeControlAbility.Range.ToString("0") + " m 이내";
                var seconds = (_loop.TimeControl.Remaining.Milliseconds + 999) / 1000;
                return (stop.IsInitial ? "시계 정지 중" : "정지 중 · [F] 해제") + " · 남은 게임 시간 " + seconds + "초";
            }
        }
        public bool IsControlling => _telekinesis.TryGetActive(_loop.Protagonist, out _);
        public float ProbeDistance => System.Math.Max(_telekinesis.Range, Domain.Abilities.TimeControlAbility.Range);
        public string Hint(EntityId target, float distance)
        {
            if (!IsActive || IsChoosing) return null;
            var hint = _items.GetHeldItems(_loop.Protagonist).Count > 0 ? "[E] 놓기" : null;
            if (target.IsValid && !_loop.Commerce.IsForSale(target) && _items.TryGetPlacement(target, out var placement) && placement.Kind == ItemPlacementKind.InWorld)
            {
                if (distance <= _items.MaxReach && hint == null) hint = "[E] 줍기";
                if (!IsControlling && _telekinesis.IsAvailableTo(_loop.Protagonist) && distance <= _telekinesis.Range
                    && _loop.World.Items.TryGetMass(target, out var mass) && mass.CompareTo(_telekinesis.MaxMass) <= 0)
                    hint = Join(hint, "[F] 염력");
                if (_loop.TimeControl.IsAvailable && _loop.TimeControl.Active == null && distance <= Domain.Abilities.TimeControlAbility.Range)
                    hint = Join(hint, "[F] 시간 정지");
            }
            return IsControlling ? Join(hint, "[F] 염력 놓기") : hint;
        }
        private static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : a + "   " + b;
    }
}
