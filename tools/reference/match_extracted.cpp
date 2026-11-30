// Full-match harness: the gameplay functions of GameplayFootball/src/onthepitch/match.cpp, extracted verbatim by
// build.sh into match_extracted.inc, compiled with the original file's includes and constants.
#include "onthepitch/match.hpp"
#include "main.hpp"
#include "onthepitch/AIsupport/mentalimage.hpp"
#include "onthepitch/AIsupport/AIfunctions.hpp"
#include "scene/objects/light.hpp"
#include "base/geometry/triangle.hpp"
#include "onthepitch/player/playerofficial.hpp"
#include "managers/usereventmanager.hpp"

const unsigned int replaySize_ms = 10000;
const unsigned int camPosSize = 150;//180; //130

#include "match_extracted.inc"
