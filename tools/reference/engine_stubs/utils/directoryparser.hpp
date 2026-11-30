// harness stub of blunted2 DirectoryParser: same output format, but SORTED (the original order is the
// file system's directory order, which is not reproducible; the C# port and google-research/football sort too)
#ifndef _HPP_UTILS_DIRECTORYPARSER
#define _HPP_UTILS_DIRECTORYPARSER
#include "defines.hpp"
#include <boost/filesystem.hpp>
namespace blunted {
  class DirectoryParser {
    public:
      void Parse(boost::filesystem::path path, const std::string &extension, std::vector<std::string> &files, bool recurse = true) {
        std::vector<std::string> found;
        ParseUnsorted(path, extension, found, recurse);
        std::sort(found.begin(), found.end());
        files.insert(files.end(), found.begin(), found.end());
      }
    private:
      void ParseUnsorted(boost::filesystem::path path, const std::string &extension, std::vector<std::string> &files, bool recurse) {
        namespace fs = boost::filesystem;
        fs::directory_iterator dirIter(path), endIter;
        while (dirIter != endIter) {
          if (is_directory(dirIter->status())) {
            if (recurse) { boost::filesystem::path thePath(path); thePath /= dirIter->path().filename(); ParseUnsorted(thePath, extension, files, recurse); }
          } else {
            boost::filesystem::path thePath(path); thePath /= dirIter->path().filename();
            if (thePath.extension() == "." + extension) files.push_back(path.string() + "/" + thePath.filename().string());
          }
          dirIter++;
        }
      }
  };
}
#endif
