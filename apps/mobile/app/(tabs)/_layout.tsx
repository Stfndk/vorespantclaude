/**
 * Tab-bar layout for the authenticated store-user app (SCR-003 pattern).
 *
 * Five primary destinations:
 *   I dag   · Afhent.  · Alarmer · KPI'er · Mere
 *
 * The legacy stub files (`visits`, `rvm`, `profile`) are kept on disk only
 * because the sandbox can't delete them; they're hidden from the tab bar
 * with `href: null`. New implementations live in `pickups`, `alarms`,
 * `kpi`, and `more`.
 */

import { Tabs } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Type } from "@/constants/theme";

type IconName = React.ComponentProps<typeof MaterialCommunityIcons>["name"];

function tabIcon(name: IconName) {
  return ({ color, size }: { color: string; size: number }) => (
    <MaterialCommunityIcons name={name} size={size} color={color} />
  );
}

export default function TabsLayout() {
  return (
    <Tabs
      screenOptions={{
        tabBarActiveTintColor: Colors.drsGreenDark,
        tabBarInactiveTintColor: Colors.drsGrayLight,
        tabBarStyle: {
          backgroundColor: Colors.surfaceBase,
          borderTopColor: "#e8e8e6",
          height: 64,
          paddingTop: 6,
          paddingBottom: 8,
        },
        tabBarLabelStyle: {
          ...Type.caption,
          fontSize: 11,
          fontWeight: "500",
        },
        headerShown: false,
      }}
    >
      <Tabs.Screen
        name="index"
        options={{
          title: "I dag",
          tabBarIcon: tabIcon("home-variant-outline"),
        }}
      />
      <Tabs.Screen
        name="pickups"
        options={{
          title: "Afhent.",
          tabBarIcon: tabIcon("truck-outline"),
        }}
      />
      <Tabs.Screen
        name="alarms"
        options={{
          title: "Alarmer",
          tabBarIcon: tabIcon("alert-circle-outline"),
        }}
      />
      <Tabs.Screen
        name="kpi"
        options={{
          title: "KPI'er",
          tabBarIcon: tabIcon("chart-line"),
        }}
      />
      <Tabs.Screen
        name="more"
        options={{
          title: "Mere",
          tabBarIcon: tabIcon("dots-horizontal"),
        }}
      />

      {/* Hidden legacy stubs — cannot be deleted in the sandbox */}
      <Tabs.Screen name="visits"  options={{ href: null }} />
      <Tabs.Screen name="rvm"     options={{ href: null }} />
      <Tabs.Screen name="profile" options={{ href: null }} />
    </Tabs>
  );
}
