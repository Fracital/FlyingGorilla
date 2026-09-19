const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const root = path.resolve(__dirname, '../..');
const manager = fs.readFileSync(path.join(root, 'Assets/Scripts/Assembly-CSharp/UIManager.cs'), 'utf8');
const tabs = fs.readFileSync(path.join(root, 'Assets/Scripts/Assembly-CSharp/TabUI.cs'), 'utf8');

test('fresh-run shortcut requires the selected Play tab', () => {
  const titleStart = manager.indexOf('if (GameController.CurrentState == MainState.Title)');
  const selectedTab = manager.indexOf('IsCurrentTabContent(mainView)', titleStart);
  const prepareLevel = manager.indexOf('GamePlayManager.SetNextRandomLevel()', titleStart);
  assert.ok(titleStart >= 0, 'title shortcut branch is missing');
  assert.ok(selectedTab > titleStart, 'Play-tab selection guard is missing');
  assert.ok(prepareLevel > selectedTab, 'level preparation must happen after the Play-tab guard');
});

test('retry, next-stage, and pre-round shortcuts remain independent', () => {
  const titleStart = manager.indexOf('if (GameController.CurrentState == MainState.Title)');
  assert.ok(manager.indexOf('GamePlayManager.CurrentState == GameState.LevelClear') < titleStart);
  assert.ok(manager.indexOf('GamePlayManager.CurrentState == GameState.GameOver') < titleStart);
  assert.ok(manager.indexOf('GamePlayManager.CurrentState == GameState.Prepare') < titleStart);
});

test('TabUI exposes selected content without relying on hierarchy visibility', () => {
  assert.match(tabs, /public bool IsCurrentTabContent\(UIView content\)/);
  assert.match(tabs, /currentTab\.tabContent == content/);
});