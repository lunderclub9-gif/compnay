package com.companyguard.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent { CompanyGuardApp() }
    }
}

@Composable
fun CompanyGuardApp() {
    val nav = rememberNavController()
    NavHost(navController = nav, startDestination = "login") {
        composable("login") { Text("Connexion COMPANY GUARD") }
        composable("dashboard") { Text("Tableau de bord") }
        composable("reminders") { Text("Rappels") }
        composable("tasks") { Text("Tâches") }
        composable("contracts") { Text("Contrats") }
        composable("documents") { Text("Documents") }
    }
}