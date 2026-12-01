import Foundation

struct ProjectFiles {
    let directory: URL
    let fm = FileManager.default

    func url(_ name: String) -> URL {
        directory.appendingPathComponent(name).appendingPathExtension("partproject")
    }

    func owns(_ file: URL, id: String) -> Bool {
        guard let data = try? Data(contentsOf: file),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return false }
        return object["project"] as? String == id
    }

    func existing(_ id: String) throws -> URL? {
        let key = "projectFile." + id
        var candidates = [url(id)]
        if let filename = UserDefaults.standard.string(forKey: key) {
            candidates.insert(directory.appendingPathComponent(filename), at: 0)
        }
        if let file = candidates.first(where: { owns($0, id: id) }) { return file }
        // Recover projects renamed in Finder and copies restored to a new Mac.
        let files = try fm.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)
        return files.first { $0.pathExtension == "partproject" && owns($0, id: id) }
    }

    func available(_ suggested: String) -> URL {
        let clean = suggested.components(separatedBy: CharacterSet(charactersIn: "/:\\").union(.controlCharacters)).joined(separator: " ")
            .trimmingCharacters(in: .whitespacesAndNewlines.union(CharacterSet(charactersIn: ".")))
        let name = clean.isEmpty ? "未命名项目" : String(clean.prefix(60).unicodeScalars.prefix(60))
        var candidate = url(name), n = 2
        while fm.fileExists(atPath: candidate.path) {
            candidate = url("\(name) (\(n))"); n += 1
        }
        return candidate
    }
}
