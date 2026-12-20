import Foundation

public struct Fixtures: Decodable {
    public struct Group: Decodable {
        public let id: Int, title: String, x, y, width, headerHeight: Double, portalTab: Bool
    }
    public struct Scene: Decodable {
        public let groups: [Group], order: [Int], pointer: [[Double]], exit: [Double]
    }
    public struct Resident: Decodable {
        public let x, y, width, height: Double, items: Int
    }
    public let scenes: [Scene], resident: Resident, stepMS, itemsPerGroup, hoverCloseMs: [Int], roundTrips: Int
    public static func load() throws -> Self {
        let url = Bundle.main.url(forResource: "fixtures", withExtension: "json") ?? Bundle.module.url(forResource: "fixtures", withExtension: "json")!
        return try JSONDecoder().decode(Self.self, from: Data(contentsOf: url))
    }
}

public struct Roll {
    public private(set) var height = 40.0, target = 40.0
    private var start = 0.0, from = 40.0, duration = 0.0
    public init() {}
    public var moving: Bool { height != target }
    public mutating func aim(_ goal: Double, range: Double, now: Double, instant: Bool = false) {
        if instant { height = goal; target = goal; return }
        guard goal != target else { return }
        from = height
        target = goal
        start = now
        duration = max(0.075, 0.345 * sqrt(min(1, abs(goal-from)/max(1,range))))
    }
    public mutating func tick(_ now: Double) {
        guard moving else { return }
        let t = max(0,(now-start)/duration)
        if t >= 1 { height = target; return }
        let p = (t < 0.04 ? t*t/0.08 : t > 0.70 ? 0.83-(1-t)*(1-t)/0.60 : t-0.02)/0.83
        height = from + (target-from)*p
    }
}

public struct Hover {
    public private(set) var inside = false, suppressed = false
    public private(set) var deadline: Double?
    public init() {}
    public mutating func enter() {
        inside = true
        deadline = nil
    }
    public mutating func leave(now: Double, delay: Double) {
        inside = false
        suppressed = false
        deadline = now + delay
    }
    public mutating func toggle() { suppressed.toggle() }
    public mutating func due(_ now: Double) -> Bool {
        guard let deadline, now >= deadline else { return false }
        self.deadline = nil
        return true
    }
}
